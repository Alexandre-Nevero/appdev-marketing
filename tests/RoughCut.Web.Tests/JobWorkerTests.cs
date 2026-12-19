using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// The background worker inside the real app, and the single-instance guard (FRD §5.3, F-007).
public sealed class JobWorkerTests
{
    [Test]
    public void Only_one_app_at_a_time_can_hold_the_worker_lock()
    {
        var folder = Directory.CreateTempSubdirectory("roughcut-lock-").FullName;
        try
        {
            using (var first = InstanceLock.TryAcquire(folder))
            {
                Assert.That(first, Is.Not.Null);
                Assert.That(InstanceLock.TryAcquire(folder), Is.Null);   // a second copy of the app does not run jobs
            }

            using var afterwards = InstanceLock.TryAcquire(folder);
            Assert.That(afterwards, Is.Not.Null);                          // released when the first app stops
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task The_running_app_picks_up_a_submitted_job_and_finishes_it()
    {
        // Arrange
        var handler = new TestHandler();
        using var app = new TestApp(services => services.AddSingleton<IJobHandler>(handler));
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        Guid jobId = default;
        app.WithDb(db =>
        {
            var project = new Project { OwnerId = db.Users.Single().Id, Title = "Lesson", State = SourceState.Ready };
            db.Projects.Add(project);
            db.SaveChanges();
            using var scope = app.Services.CreateScope();
            jobId = scope.ServiceProvider.GetRequiredService<JobQueue>()
                .SubmitAsync(project.OwnerId, project.Id, JobType.Transcribe, "k").GetAwaiter().GetResult().Job!.Id;
        });

        // Act
        var state = JobState.Queued;
        for (var i = 0; i < 300 && state != JobState.Succeeded; i++)   // up to 30 s: the whole suite runs many apps at once
        {
            await Task.Delay(100);
            app.WithDb(db => state = db.Jobs.Single(j => j.Id == jobId).State);
        }

        // Assert
        Assert.That(state, Is.EqualTo(JobState.Succeeded));
        Assert.That(handler.Runs, Is.EqualTo(1));
    }

    // Audit 2026-12 (issue 6): a copy of the app that started while another one held the worker lock takes over when
    // that copy stops. It first recovers what the other copy left Running, then runs the queue.
    [Test]
    public async Task A_standby_app_takes_over_the_worker_when_the_other_copy_stops()
    {
        var handler = new TestHandler();
        using var app = new TestApp(services => services.AddSingleton<IJobHandler>(handler));
        var other = InstanceLock.TryAcquire(app.Root);   // another copy of the app is running jobs
        Assert.That(other, Is.Not.Null);
        Guid queued = default, interrupted = default;
        try
        {
            await app.CreateOwnerAsync("owner", "Correct-horse-9");
            app.WithDb(db =>
            {
                var project = new Project { OwnerId = db.Users.Single().Id, Title = "Lesson", State = SourceState.Ready };
                db.Projects.Add(project);
                var running = new JobRecord { ProjectId = project.Id, OwnerId = project.OwnerId, Type = JobType.Transcribe,
                    RequestKey = "left-running", State = JobState.Running, Generation = 1, Attempts = 1, StartedAtUtc = DateTime.UtcNow };
                var waiting = new JobRecord { ProjectId = project.Id, OwnerId = project.OwnerId, Type = JobType.Transcribe, RequestKey = "waiting" };
                db.Jobs.AddRange(running, waiting);
                db.SaveChanges();
                (interrupted, queued) = (running.Id, waiting.Id);
            });

            await Task.Delay(1500);
            Assert.That(handler.Runs, Is.EqualTo(0));   // the other copy holds the lock: this one runs nothing
        }
        finally
        {
            other!.Dispose();                // the other copy stops
        }

        var states = (JobState.Queued, JobState.Running);
        for (var i = 0; i < 300 && states != (JobState.Succeeded, JobState.Succeeded); i++)
        {
            await Task.Delay(100);
            app.WithDb(db => states = (db.Jobs.Single(j => j.Id == queued).State, db.Jobs.Single(j => j.Id == interrupted).State));
        }

        Assert.That(states, Is.EqualTo((JobState.Succeeded, JobState.Succeeded)));
        app.WithDb(db => Assert.That(db.Jobs.Single(j => j.Id == interrupted).Generation, Is.EqualTo(3)));   // fenced by recovery, then claimed
    }

    // A copy on standby runs no job, no recovery and no start-up cleanup, but this computer is the only one that can
    // see its own tools exit. So it still clears the records of its own exited tools, each only while it still names
    // that exact process; the copy running jobs waits on them. Records of another computer, or of an unknown one
    // (saved before computers were recorded), and its own live tools stay.
    [Test]
    public async Task A_standby_app_releases_only_its_own_exited_tools_and_runs_nothing_else()
    {
        const int Gone = 2_000_000_001;   // a process ID no computer here is running
        var handler = new TestHandler();
        using var app = new TestApp(services => services.AddSingleton<IJobHandler>(handler));
        var other = InstanceLock.TryAcquire(app.Root);   // another copy of the app is running jobs
        Assert.That(other, Is.Not.Null);
        try
        {
            await app.CreateOwnerAsync("owner", "Correct-horse-9");
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            var earlier = DateTime.UtcNow.AddMinutes(-5);
            JobRecord ownExited = null!, ownLive = null!, foreign = null!, unknown = null!, queued = null!, interrupted = null!;
            app.WithDb(db =>
            {
                var project = new Project { OwnerId = db.Users.Single().Id, Title = "Lesson", State = SourceState.Ready };
                db.Projects.Add(project);
                JobRecord Job(string key, JobState state, string? host, int? pid, DateTime? started) => new()
                {
                    ProjectId = project.Id, OwnerId = project.OwnerId, Type = JobType.Transcribe, RequestKey = key, State = state,
                    Generation = 1, Attempts = 1, StuckProcessHost = host, StuckProcessId = pid, StuckProcessStartedAtUtc = started,
                };
                ownExited = Job("own-exited", JobState.Failed, Environment.MachineName, Gone, earlier);
                ownLive = Job("own-live", JobState.Failed, Environment.MachineName, self.Id, self.StartTime.ToUniversalTime());
                foreign = Job("foreign", JobState.Failed, "host-a", Gone + 1, earlier);
                unknown = Job("unknown", JobState.Failed, null, Gone + 2, earlier);
                queued = Job("queued", JobState.Queued, null, null, null);
                queued.Generation = queued.Attempts = 0;
                interrupted = Job("interrupted", JobState.Running, null, null, null);
                db.Jobs.AddRange(ownExited, ownLive, foreign, unknown, queued, interrupted);
                db.SaveChanges();
            });
            var leftover = Directory.CreateDirectory(Path.Combine(app.Root, "jobs", Guid.NewGuid().ToString("N"))).FullName;

            int? released = Gone;
            for (var i = 0; i < 300 && released is not null; i++)   // up to 30 s: the whole suite runs many apps at once
            {
                await Task.Delay(100);
                app.WithDb(db => released = db.Jobs.Single(j => j.Id == ownExited.Id).StuckProcessId);
            }

            Assert.That(released, Is.Null);
            app.WithDb(db =>
            {
                JobRecord Load(JobRecord job) => db.Jobs.AsNoTracking().Single(j => j.Id == job.Id);
                Assert.That(Load(ownExited).StuckProcessHost, Is.Null);
                Assert.That((Load(ownLive).StuckProcessHost, Load(ownLive).StuckProcessId), Is.EqualTo((Environment.MachineName, self.Id)));
                Assert.That((Load(foreign).StuckProcessHost, Load(foreign).StuckProcessId), Is.EqualTo(("host-a", Gone + 1)));
                Assert.That((Load(unknown).StuckProcessHost, Load(unknown).StuckProcessId), Is.EqualTo(((string?)null, Gone + 2)));
                Assert.That(Load(queued).State, Is.EqualTo(JobState.Queued));                                   // no job started
                Assert.That((Load(interrupted).State, Load(interrupted).Generation), Is.EqualTo((JobState.Running, 1)));   // no recovery
            });
            Assert.That(Directory.Exists(leftover), Is.True);                                                // no start-up cleanup
            Assert.That(handler.Runs, Is.EqualTo(0));
        }
        finally
        {
            other!.Dispose();
        }
    }
}
