using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// The background worker inside the real app, and the single-instance guard (FRD §5.3, F-007).
public sealed class JobWorkerTests
{
    [Fact]
    public void Only_one_app_at_a_time_can_hold_the_worker_lock()
    {
        var folder = Directory.CreateTempSubdirectory("roughcut-lock-").FullName;
        try
        {
            using (var first = InstanceLock.TryAcquire(folder))
            {
                Assert.NotNull(first);
                Assert.Null(InstanceLock.TryAcquire(folder));   // a second copy of the app does not run jobs
            }

            using var afterwards = InstanceLock.TryAcquire(folder);
            Assert.NotNull(afterwards);                          // released when the first app stops
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task The_running_app_picks_up_a_submitted_job_and_finishes_it()
    {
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

        var state = JobState.Queued;
        for (var i = 0; i < 300 && state != JobState.Succeeded; i++)   // up to 30 s: the whole suite runs many apps at once
        {
            await Task.Delay(100);
            app.WithDb(db => state = db.Jobs.Single(j => j.Id == jobId).State);
        }

        Assert.Equal(JobState.Succeeded, state);
        Assert.Equal(1, handler.Runs);
    }
}
