using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// 2026-12 backend audit, issue 7: which tool a job is running is shared through the database, not only through the
// memory of the copy that started it. Deletion served by any copy of the app waits for it, and a copy that takes
// over after a crash holds a tool the crashed copy left running (FRD §5.3: cleanup waits for worker termination).
[Category("RealMedia")]
public sealed class LiveToolTests
{
    readonly TestHandler handler = new();
    TestApp app = null!;
    string owner = "";
    Guid project;
    string original = "";
    readonly List<Process> spawned = [];

    // Tiny frames at real-time speed (-re): runs for `seconds` without starving tests beside it.
    static string[] Busy(int seconds) =>
        ["-hide_banner", "-loglevel", "error", "-re", "-f", "lavfi", "-i", "testsrc2=size=32x32:rate=5", "-t", $"{seconds}", "-f", "null", "-"];

    [SetUp]
    public async Task InitializeAsync()
    {
        // No background worker in this copy: it serves requests while another copy (or nobody) runs the jobs.
        app = new TestApp(services =>
        {
            services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker)));
            services.AddSingleton<IJobHandler>(handler);
        });
        await app.CreateOwnerAsync("owner", "Correct-horse-9");
        project = Guid.NewGuid();
        var folder = Path.Combine(app.Root, "sources", project.ToString("N"));
        Directory.CreateDirectory(folder);
        original = Path.Combine(folder, "original.mp4");
        File.WriteAllText(original, "private bytes");
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "lesson.mp4", Sha256 = new string('a', 64), DurationMs = 6000, StoredPath = original });
            db.SaveChanges();
        });
    }

    [TearDown]
    public Task DisposeAsync()
    {
        foreach (var process in spawned)
        {
            try { process.Kill(entireProcessTree: true); process.WaitForExit(5_000); } catch (InvalidOperationException) { }
            process.Dispose();
        }
        app.Dispose();
        return Task.CompletedTask;
    }

    Guid AddJob(JobState state, Action<JobRecord>? arrange = null)
    {
        var job = new JobRecord { ProjectId = project, OwnerId = owner, Type = JobType.Transcribe, RequestKey = Guid.NewGuid().ToString(),
            State = state, Generation = 1, Attempts = 1, StartedAtUtc = DateTime.UtcNow };
        arrange?.Invoke(job);
        app.WithDb(db =>
        {
            db.Jobs.Add(job);
            db.SaveChanges();
        });
        return job.Id;
    }

    async Task<DeletionResult> DeleteAsync()
    {
        using var scope = app.Services.CreateScope();
        var deletion = scope.ServiceProvider.GetRequiredService<ProjectDeletion>();
        deletion.WorkerGrace = TimeSpan.FromSeconds(1);
        return await deletion.DeleteAsync(owner, project);
    }

    [Test]
    public async Task Deletion_in_a_copy_that_is_not_running_the_job_waits_for_it()
    {
        // Arrange
        AddJob(JobState.Running);   // another copy of the app is running it right now

        // Act
        var result = await DeleteAsync();

        // Assert
        Assert.That(result.State, Is.EqualTo(ProjectLifecycle.CleanupFailed));   // not proven stopped: retried later
        Assert.That(File.Exists(original), Is.True);
    }

    [Test]
    public async Task Deletion_waits_for_a_recorded_tool_that_is_still_alive()
    {
        // Arrange
        var tool = Process.Start(new ProcessStartInfo(TestTools.Ffmpeg(), Busy(60)) { UseShellExecute = false, CreateNoWindow = true })!;
        spawned.Add(tool);
        // The job already ended (its copy crashed), but the tool it started was left running.
        AddJob(JobState.Failed, j => (j.StuckProcessHost, j.StuckProcessId, j.StuckProcessStartedAtUtc) =
            (Environment.MachineName, tool.Id, tool.StartTime.ToUniversalTime()));   // recorded by this computer

        // Act
        var result = await DeleteAsync();

        // Assert
        Assert.That(result.State, Is.EqualTo(ProjectLifecycle.CleanupFailed));
        Assert.That(File.Exists(original), Is.True);
    }

    [Test]
    public async Task A_running_tool_is_recorded_on_its_job_until_it_exits()
    {
        (int? Pid, DateTime? Started) seen = default;
        handler.Behaviour = async (run, cancellation) =>
        {
            var tool = ToolProcess.RunAsync(TestTools.Ffmpeg(), Busy(2), run.Log, cancellation, watch: run.Tools);
            for (var i = 0; i < 50 && seen.Pid is null; i++)
            {
                await Task.Delay(100, cancellation);
                app.WithDb(db => seen = db.Jobs.AsNoTracking().Where(j => j.Id == run.JobId)
                    .Select(j => new ValueTuple<int?, DateTime?>(j.StuckProcessId, j.StuckProcessStartedAtUtc)).Single());
            }
            await tool;
            return JobOutcome.Success();
        };
        Guid jobId = default;
        app.WithDb(db =>
        {
            var job = new JobRecord { ProjectId = project, OwnerId = owner, Type = JobType.Transcribe, RequestKey = "k" };
            db.Jobs.Add(job);
            db.SaveChanges();
            jobId = job.Id;
        });

        using (var scope = app.Services.CreateScope())
            Assert.That(await scope.ServiceProvider.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None), Is.True);

        Assert.That(seen.Pid, Is.Not.Null);       // while it ran, any copy of the app could see it
        Assert.That(seen.Started, Is.Not.Null);
        app.WithDb(db =>
        {
            var job = db.Jobs.AsNoTracking().Single(j => j.Id == jobId);
            Assert.That(job.State, Is.EqualTo(JobState.Succeeded));
            Assert.That(job.StuckProcessId, Is.Null);   // it exited: nothing is held
        });
    }

    // 2026-12 final review, finding 2: a tool whose record cannot be made is stopped, and its exit is seen. One that
    // outlives its kill is reported stuck (quarantine), never handed back as an ordinary failure while it still runs.
    [Test]
    public async Task A_tool_that_cannot_be_recorded_and_will_not_stop_is_reported_stuck()
    {
        var watch = new ToolWatch((_, _) => throw new InvalidOperationException("The database is unavailable."), _ => Task.CompletedTask);

        var stuck = Assert.ThrowsAsync<ToolStuckException>(() => ToolProcess.RunAsync(TestTools.Ffmpeg(), Busy(60),
            new CappedLog(), CancellationToken.None, kill: _ => { }, watch: watch));

        var tool = Process.GetProcessById(stuck.ProcessId);
        spawned.Add(tool);
        Assert.That(StuckProcess.IsAlive(stuck.ProcessId, stuck.StartedAtUtc), Is.True);
    }

    // 2026-12 final review, finding 1: an ffprobe stopped by its time limit (or a cancel) is killed and its exit is
    // observed before the probe returns, so its record is released, never left naming a tool that may still run.
    [Test]
    public async Task A_probe_stopped_early_is_killed_and_its_exit_seen_before_its_record_is_released()
    {
        var started = new List<int>();
        var exited = new List<int>();
        var watch = new ToolWatch((pid, _) => { started.Add(pid); return Task.CompletedTask; }, pid => { exited.Add(pid); return Task.CompletedTask; });
        var probe = new MediaProbe(Microsoft.Extensions.Options.Options.Create(new LocalToolsOptions { FfprobePath = TestTools.Ffprobe() }))
        {
            Timeout = TimeSpan.FromMilliseconds(1),
        };

        Assert.CatchAsync<OperationCanceledException>(() =>
            probe.ProbeAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media", "valid.mp4"), CancellationToken.None, watch));

        var pid = Expect.Single(started);
        Assert.That(exited, Is.EqualTo([pid]));
        Assert.That(StuckProcess.IsAlive(pid, null), Is.False);
    }

    // A run that no longer owns its job (a newer run took it) cannot record a tool, so it cannot start one.
    [Test]
    public async Task A_run_that_lost_its_job_cannot_start_an_unrecorded_tool()
    {
        // Arrange
        Exception? refused = null;
        handler.Behaviour = async (run, cancellation) =>
        {
            app.WithDb(db => { using var tx = db.Database.BeginTransaction(); db.Jobs.Where(j => j.Id == run.JobId).ExecuteUpdate(s => s.SetProperty(j => j.Generation, j => j.Generation + 1)); tx.Commit(); });
            try { await ToolProcess.RunAsync(TestTools.Ffmpeg(), Busy(2), run.Log, cancellation, watch: run.Tools); }
            catch (Exception e) { refused = e; }
            return JobOutcome.Success();
        };
        var job = AddJob(JobState.Queued, j => (j.Generation, j.Attempts, j.StartedAtUtc) = (0, 0, null));

        // Act
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None);

        // Assert
        // Refused at once when the record could not be made. Before the fix the tool ran with no record naming it
        // until the cancel watcher noticed the lost job and killed it (an OperationCanceledException).
        Expect.Type<InvalidOperationException>(refused);
        app.WithDb(db => Assert.That(db.Jobs.AsNoTracking().Single(j => j.Id == job).StuckProcessId, Is.Null));
    }

    // A run fenced off its job whose tool will not stop must not replace the record of the newer run's live tool;
    // this copy still holds its own stuck tool in memory.
    [Test]
    public async Task A_stuck_tool_of_an_older_run_never_replaces_the_newer_runs_record()
    {
        // Arrange
        var older = Process.Start(new ProcessStartInfo(TestTools.Ffmpeg(), Busy(60)) { UseShellExecute = false, CreateNoWindow = true })!;
        var newer = Process.Start(new ProcessStartInfo(TestTools.Ffmpeg(), Busy(60)) { UseShellExecute = false, CreateNoWindow = true })!;
        spawned.AddRange([older, newer]);
        handler.Behaviour = (run, _) =>
        {
            app.WithDb(db => { using var tx = db.Database.BeginTransaction(); db.Jobs.Where(j => j.Id == run.JobId).ExecuteUpdate(s => s
                .SetProperty(j => j.Generation, j => j.Generation + 1)
                .SetProperty(j => j.StuckProcessId, newer.Id)
                .SetProperty(j => j.StuckProcessStartedAtUtc, newer.StartTime.ToUniversalTime())); tx.Commit(); });
            throw new ToolStuckException(older.Id, older.StartTime.ToUniversalTime());
        };
        var job = AddJob(JobState.Queued, j => (j.Generation, j.Attempts, j.StartedAtUtc) = (0, 0, null));

        // Act
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None);

        // Assert
        app.WithDb(db => Assert.That(db.Jobs.AsNoTracking().Single(j => j.Id == job).StuckProcessId, Is.EqualTo(newer.Id)));
        Assert.That(app.Services.GetRequiredService<ActiveRuns>().Busy(job), Is.True);
    }

    // Releasing a tool clears only the record of that exact process (same ID and start time).
    [Test]
    public async Task A_tool_exit_never_clears_the_record_of_a_different_process_with_the_same_id()
    {
        // Arrange
        var other = DateTime.UtcNow.AddMinutes(-5);
        handler.Behaviour = async (run, _) =>
        {
            await run.Tools!.StartedAsync(4242, DateTime.UtcNow);
            // Meanwhile the record came to name another process that happens to reuse the same ID.
            app.WithDb(db => { using var tx = db.Database.BeginTransaction(); db.Jobs.Where(j => j.Id == run.JobId).ExecuteUpdate(s => s.SetProperty(j => j.StuckProcessStartedAtUtc, other)); tx.Commit(); });
            await run.Tools.ExitedAsync(4242);
            return JobOutcome.Success();
        };
        var job = AddJob(JobState.Queued, j => (j.Generation, j.Attempts, j.StartedAtUtc) = (0, 0, null));

        // Act
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None);

        // Assert
        app.WithDb(db => Assert.That(db.Jobs.AsNoTracking().Single(j => j.Id == job).StuckProcessId, Is.EqualTo(4242)));
    }

    // A listed process the app may not inspect (another account's, or protected) counts as alive: .NET reports such a
    // process as exited, which would release a job under a live tool. IDs that are never a tool count as gone.
    [Test]
    public void A_process_the_app_may_not_inspect_counts_as_alive_and_invalid_ids_as_gone()
    {
        if (!OperatingSystem.IsWindows()) return;
        var protectedProcess = Process.GetProcessesByName("lsass").Single();

        Assert.That(StuckProcess.IsAlive(protectedProcess.Id, DateTime.UtcNow.AddDays(-1)), Is.True);
        Assert.That(StuckProcess.IsAlive(protectedProcess.Id, null), Is.True);
        Assert.That(StuckProcess.IsAlive(0, null), Is.False);    // the Idle process
        Assert.That(StuckProcess.IsAlive(4, null), Is.False);    // System
        Assert.That(StuckProcess.IsAlive(-1, null), Is.False);
    }

    [Test]
    public async Task After_a_crash_the_new_worker_holds_a_tool_the_old_one_left_running()
    {
        // Arrange
        var tool = Process.Start(new ProcessStartInfo(TestTools.Ffmpeg(), Busy(60)) { UseShellExecute = false, CreateNoWindow = true })!;
        spawned.Add(tool);
        var job = AddJob(JobState.Running, j => (j.StuckProcessHost, j.StuckProcessId, j.StuckProcessStartedAtUtc) =
            (Environment.MachineName, tool.Id, tool.StartTime.ToUniversalTime()));   // recorded by this computer
        var work = Path.Combine(app.Root, "jobs", job.ToString("N"));
        Directory.CreateDirectory(work);

        // Act
        using (var scope = app.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<JobRunner>().RecoverAsync();
            await scope.ServiceProvider.GetRequiredService<StartupCleanup>().RunAsync();
        }

        // Assert
        Assert.That(app.Services.GetRequiredService<ActiveRuns>().Busy(job), Is.True);
        Assert.That(Directory.Exists(work), Is.True);   // the tool may still be writing there
    }
}
