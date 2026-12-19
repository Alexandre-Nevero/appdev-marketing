using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// FRD F-007, §4 and Q:jobs: submitting, de-duplicating, limiting and cancelling jobs.
public sealed class JobQueueTests : IDisposable
{
    readonly JobTestBed bed = new();

    public void Dispose() => bed.Dispose();

    Task<JobRecord?> Cancel(Guid job, string owner = "owner-1") =>
        bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync(owner, job));

    [Test]
    public async Task A_submitted_job_is_saved_as_queued_before_anything_runs()
    {
        // Act
        var result = await bed.Submit();

        // Assert
        Assert.That(result.Error, Is.Null);
        var job = bed.Load(result.Job!.Id);
        Assert.That(job.State, Is.EqualTo(JobState.Queued));
        Assert.That((job.Attempts, job.Generation), Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Submitting_the_same_input_twice_returns_the_existing_job()
    {
        var first = await bed.Submit(key: "transcript-v1");
        var second = await bed.Submit(key: "transcript-v1");

        Assert.That(second.Job!.Id, Is.EqualTo(first.Job!.Id));
        Assert.That(bed.Use(s => s.GetRequiredService<RoughCut.Web.Data.ApplicationDbContext>().Jobs.Count()), Is.EqualTo(1));
    }

    [Test]
    public async Task A_different_input_is_a_new_job()
    {
        var first = await bed.Submit(key: "transcript-v1");
        var second = await bed.Submit(key: "transcript-v2");

        Assert.That(second.Job!.Id, Is.Not.EqualTo(first.Job!.Id));
    }

    [Test]
    public async Task At_most_five_jobs_can_wait_per_owner()
    {
        // Arrange
        for (var i = 1; i <= 5; i++) Assert.That((await bed.Submit(key: $"k{i}")).Error, Is.Null);

        // Act
        var sixth = await bed.Submit(key: "k6");

        // Assert
        Assert.That(sixth.Job, Is.Null);
        Assert.That(sixth.Error, Is.EqualTo("Processing queue is full. Wait or cancel a job."));   // ERR-007
    }

    [Test]
    public async Task Someone_elses_project_cannot_get_jobs()
    {
        // Act
        var result = await bed.Submit(project: bed.OtherOwnersProject);

        // Assert
        Assert.That(result.Job, Is.Null);
        Assert.That(result.Error, Is.EqualTo("Sign in or open a project you own."));   // ERR-004
    }

    [Test]
    public async Task Cancelling_a_queued_job_cancels_it_at_once()
    {
        // Arrange
        var job = (await bed.Submit()).Job!;

        // Act
        var cancelled = await Cancel(job.Id);

        // Assert
        Assert.That(cancelled!.State, Is.EqualTo(JobState.Cancelled));
        Assert.That(bed.Load(job.Id).FinishedAtUtc, Is.Not.Null);
    }

    [Test]
    public async Task Cancelling_a_running_job_asks_the_worker_to_stop()
    {
        // Arrange
        var job = (await bed.Submit()).Job!;
        bed.WithDb(db =>
        {
            db.Jobs.Single(j => j.Id == job.Id).State = JobState.Running;
            db.SaveChanges();
        });

        // Act
        var cancelled = await Cancel(job.Id);

        // Assert
        Assert.That(cancelled!.State, Is.EqualTo(JobState.CancelRequested));
    }

    [Test]
    public async Task Cancelling_twice_is_harmless_and_a_finished_job_stays_finished()
    {
        // Arrange
        var job = (await bed.Submit()).Job!;
        await Cancel(job.Id);

        // Act
        var again = await Cancel(job.Id);

        // Assert
        Assert.That(again!.State, Is.EqualTo(JobState.Cancelled));
    }

    [Test]
    public async Task Someone_else_cannot_cancel_your_job()
    {
        // Act
        var job = (await bed.Submit()).Job!;

        // Assert
        Assert.That(await Cancel(job.Id, owner: "owner-2"), Is.Null);
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Queued));
    }

    [Test]
    public async Task A_cancelled_input_can_be_submitted_again_as_a_new_job()
    {
        // Arrange
        var first = (await bed.Submit(key: "k")).Job!;
        await Cancel(first.Id);

        // Act
        var again = await bed.Submit(key: "k");

        // Assert
        Assert.That(again.Job!.Id, Is.Not.EqualTo(first.Id));
    }

    [Test]
    public async Task The_export_screen_gets_the_projects_jobs_as_rows()
    {
        // Arrange
        await bed.Submit(JobType.Transcribe, key: "a");
        await bed.Submit(JobType.Render, key: "b");

        // Act
        var rows = await bed.UseAsync(s => s.GetRequiredService<JobQueue>().ForProjectAsync("owner-1", bed.Project));

        // Assert
        Assert.That(rows.Select(r => r.Name), Is.EqualTo(["Render", "Transcription"]));   // newest first
        Expect.Each(rows, r => Assert.That(r.State, Is.EqualTo(JobState.Queued)));
        Assert.That(await bed.UseAsync(s => s.GetRequiredService<JobQueue>().ForProjectAsync("owner-2", bed.Project)), Is.Empty);
    }
}
