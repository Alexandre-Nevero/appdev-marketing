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

    [Fact]
    public async Task A_submitted_job_is_saved_as_queued_before_anything_runs()
    {
        var result = await bed.Submit();

        Assert.Null(result.Error);
        var job = bed.Load(result.Job!.Id);
        Assert.Equal(JobState.Queued, job.State);
        Assert.Equal((0, 0), (job.Attempts, job.Generation));
    }

    [Fact]
    public async Task Submitting_the_same_input_twice_returns_the_existing_job()
    {
        var first = await bed.Submit(key: "transcript-v1");
        var second = await bed.Submit(key: "transcript-v1");

        Assert.Equal(first.Job!.Id, second.Job!.Id);
        Assert.Equal(1, bed.Use(s => s.GetRequiredService<RoughCut.Web.Data.RoughCutDb>().Jobs.Count()));
    }

    [Fact]
    public async Task A_different_input_is_a_new_job()
    {
        var first = await bed.Submit(key: "transcript-v1");
        var second = await bed.Submit(key: "transcript-v2");

        Assert.NotEqual(first.Job!.Id, second.Job!.Id);
    }

    [Fact]
    public async Task At_most_five_jobs_can_wait_per_owner()
    {
        for (var i = 1; i <= 5; i++) Assert.Null((await bed.Submit(key: $"k{i}")).Error);

        var sixth = await bed.Submit(key: "k6");

        Assert.Null(sixth.Job);
        Assert.Equal("Processing queue is full. Wait or cancel a job.", sixth.Error);   // ERR-007
    }

    [Fact]
    public async Task Someone_elses_project_cannot_get_jobs()
    {
        var result = await bed.Submit(project: bed.OtherOwnersProject);

        Assert.Null(result.Job);
        Assert.Equal("Sign in or open a project you own.", result.Error);   // ERR-004
    }

    [Fact]
    public async Task Cancelling_a_queued_job_cancels_it_at_once()
    {
        var job = (await bed.Submit()).Job!;

        var cancelled = await Cancel(job.Id);

        Assert.Equal(JobState.Cancelled, cancelled!.State);
        Assert.NotNull(bed.Load(job.Id).FinishedAtUtc);
    }

    [Fact]
    public async Task Cancelling_a_running_job_asks_the_worker_to_stop()
    {
        var job = (await bed.Submit()).Job!;
        bed.WithDb(db =>
        {
            db.Jobs.Single(j => j.Id == job.Id).State = JobState.Running;
            db.SaveChanges();
        });

        var cancelled = await Cancel(job.Id);

        Assert.Equal(JobState.CancelRequested, cancelled!.State);
    }

    [Fact]
    public async Task Cancelling_twice_is_harmless_and_a_finished_job_stays_finished()
    {
        var job = (await bed.Submit()).Job!;
        await Cancel(job.Id);

        var again = await Cancel(job.Id);

        Assert.Equal(JobState.Cancelled, again!.State);
    }

    [Fact]
    public async Task Someone_else_cannot_cancel_your_job()
    {
        var job = (await bed.Submit()).Job!;

        Assert.Null(await Cancel(job.Id, owner: "owner-2"));
        Assert.Equal(JobState.Queued, bed.Load(job.Id).State);
    }

    [Fact]
    public async Task A_cancelled_input_can_be_submitted_again_as_a_new_job()
    {
        var first = (await bed.Submit(key: "k")).Job!;
        await Cancel(first.Id);

        var again = await bed.Submit(key: "k");

        Assert.NotEqual(first.Id, again.Job!.Id);
    }

    [Fact]
    public async Task The_export_screen_gets_the_projects_jobs_as_rows()
    {
        await bed.Submit(JobType.Transcribe, key: "a");
        await bed.Submit(JobType.Render, key: "b");

        var rows = await bed.UseAsync(s => s.GetRequiredService<JobQueue>().ForProjectAsync("owner-1", bed.Project));

        Assert.Equal(["Render", "Transcription"], rows.Select(r => r.Name));   // newest first
        Assert.All(rows, r => Assert.Equal(JobState.Queued, r.State));
        Assert.Empty(await bed.UseAsync(s => s.GetRequiredService<JobQueue>().ForProjectAsync("owner-2", bed.Project)));
    }
}
