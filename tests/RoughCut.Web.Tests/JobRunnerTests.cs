using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// FRD F-007, §4, Q:jobs and Q:recovery: running, fencing, cancelling, timing out, retrying and recovering jobs.
public sealed class JobRunnerTests : IDisposable
{
    readonly TestHandler handler = new();
    readonly JobTestBed bed;

    public JobRunnerTests() => bed = new JobTestBed(handler);

    public void Dispose() => bed.Dispose();

    Task<bool> RunNext(TimeSpan? timeout = null) => bed.UseAsync(s =>
    {
        var runner = s.GetRequiredService<JobRunner>();
        if (timeout is { } t) runner.Timeout = t;
        return runner.RunNextAsync(CancellationToken.None);
    });

    [Fact]
    public async Task With_nothing_queued_there_is_nothing_to_run()
    {
        Assert.False(await RunNext());
        Assert.Equal(0, handler.Runs);
    }

    [Fact]
    public async Task A_successful_run_ends_succeeded_with_its_stage_and_log()
    {
        handler.Behaviour = async (run, _) =>
        {
            await run.ReportAsync("Transcribing", 1_500);
            run.Log.Append("tool output line");
            return JobOutcome.Success();
        };
        var job = (await bed.Submit()).Job!;

        Assert.True(await RunNext());

        var done = bed.Load(job.Id);
        Assert.Equal(JobState.Succeeded, done.State);
        Assert.Equal(("Transcribing", 1_500L), (done.Stage, done.ProcessedMs));
        Assert.Equal("tool output line\n", done.Log);
        Assert.Equal((1, 1), (done.Attempts, done.Generation));
        Assert.NotNull(done.FinishedAtUtc);
    }

    // A result a handler wants saved, for example a transcript. Here: one event row.
    Func<RoughCutDb, Task> PublishEvent() => db =>
    {
        db.Events.Add(new AppEvent { Kind = EventKind.AnalysisCompleted, ProjectId = bed.Project });
        return Task.CompletedTask;
    };

    int Events() => bed.Use(s => s.GetRequiredService<RoughCutDb>().Events.Count());

    [Fact]
    public async Task A_successful_run_saves_its_results_together_with_success()
    {
        handler.Behaviour = (_, _) => Task.FromResult(JobOutcome.Success(PublishEvent()));
        var job = (await bed.Submit()).Job!;

        await RunNext();

        Assert.Equal(JobState.Succeeded, bed.Load(job.Id).State);
        Assert.Equal(1, Events());
    }

    [Fact]
    public async Task A_run_cancelled_while_it_worked_saves_none_of_its_results()
    {
        var job = (await bed.Submit()).Job!;
        handler.Behaviour = async (_, _) =>
        {
            await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));
            return JobOutcome.Success(PublishEvent());
        };

        await RunNext();

        Assert.Equal(JobState.Cancelled, bed.Load(job.Id).State);
        Assert.Equal(0, Events());
    }

    [Fact]
    public async Task A_publish_that_refuses_fails_the_job_with_its_message_and_saves_nothing()
    {
        // For example a render whose approval was revoked while it ran (F-006, ERR-005).
        handler.Behaviour = (_, _) => Task.FromResult(JobOutcome.Success(async db =>
        {
            await PublishEvent()(db);
            throw new PublishRefusedException("This project changed. Review the current version.");
        }));
        var job = (await bed.Submit()).Job!;

        await RunNext();

        var finished = bed.Load(job.Id);
        Assert.Equal(JobState.Failed, finished.State);
        Assert.Equal("This project changed. Review the current version.", finished.Error);
        Assert.Equal(0, Events());
    }

    [Fact]
    public async Task A_run_whose_project_started_deleting_publishes_nothing()
    {
        // F-008: a worker finishing during deletion must fail its publication check.
        var job = (await bed.Submit()).Job!;
        handler.Behaviour = (_, _) =>
        {
            bed.WithDb(db =>
            {
                db.Projects.Single(p => p.Id == bed.Project).Lifecycle = ProjectLifecycle.Deleting;
                db.SaveChanges();
            });
            return Task.FromResult(JobOutcome.Success(PublishEvent()));
        };

        await RunNext();

        Assert.Equal(JobState.Cancelled, bed.Load(job.Id).State);
        Assert.Equal(0, Events());
    }

    [Fact]
    public async Task Staged_results_are_discarded_when_they_are_not_published()
    {
        var discarded = 0;
        var job = (await bed.Submit()).Job!;
        handler.Behaviour = async (_, _) =>
        {
            await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));
            return JobOutcome.Success(PublishEvent(), discard: () => { discarded++; return Task.CompletedTask; });
        };

        await RunNext();

        Assert.Equal(JobState.Cancelled, bed.Load(job.Id).State);
        Assert.Equal(1, discarded);
    }

    [Fact]
    public async Task Published_results_are_not_discarded()
    {
        var discarded = 0;
        handler.Behaviour = (_, _) => Task.FromResult(
            JobOutcome.Success(PublishEvent(), discard: () => { discarded++; return Task.CompletedTask; }));
        await bed.Submit();

        await RunNext();

        Assert.Equal(0, discarded);
        Assert.Equal(1, Events());
    }

    [Fact]
    public async Task The_job_is_marked_running_before_the_handler_starts()
    {
        JobState? seen = null;
        var job = (await bed.Submit()).Job!;
        handler.Behaviour = (run, _) =>
        {
            seen = bed.Load(run.JobId).State;
            return Task.FromResult(JobOutcome.Success());
        };

        await RunNext();

        Assert.Equal(JobState.Running, seen);
    }

    [Fact]
    public async Task Jobs_run_oldest_first()
    {
        var first = (await bed.Submit(key: "1")).Job!;
        await bed.Submit(key: "2");
        Guid? ran = null;
        handler.Behaviour = (run, _) => { ran ??= run.JobId; return Task.FromResult(JobOutcome.Success()); };

        await RunNext();

        Assert.Equal(first.Id, ran);
    }

    [Fact]
    public async Task Cancelling_while_running_stops_the_handler_within_five_seconds_and_publishes_nothing()
    {
        handler.Behaviour = async (_, cancellation) =>
        {
            await Task.Delay(Timeout.Infinite, cancellation);   // a tool that would run forever
            return JobOutcome.Success();
        };
        var job = (await bed.Submit()).Job!;
        var running = RunNext();
        await handler.Started.Task;

        var clock = Stopwatch.StartNew();
        await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));
        await running.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"took {clock.Elapsed}");
        Assert.Equal(JobState.Cancelled, bed.Load(job.Id).State);
    }

    [Fact]
    public async Task A_handler_that_finishes_after_cancel_still_cannot_publish()
    {
        var job = (await bed.Submit()).Job!;
        handler.Behaviour = async (_, _) =>
        {
            // Cancelled while it was busy, but it ignores the token and reports success anyway.
            await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));
            return JobOutcome.Success();
        };

        await RunNext();

        Assert.Equal(JobState.Cancelled, bed.Load(job.Id).State);
    }

    [Fact]
    public async Task A_late_run_from_an_older_generation_cannot_publish()
    {
        var job = (await bed.Submit()).Job!;
        var claim = await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());
        // The app restarted meanwhile and recovery handed the job to a new generation.
        await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });

        var published = await bed.UseAsync(s =>
            s.GetRequiredService<JobRunner>().FinishAsync(claim!.JobId, claim.Generation, JobOutcome.Success(), "late"));

        Assert.False(published);
        Assert.NotEqual(JobState.Succeeded, bed.Load(job.Id).State);
    }

    [Fact]
    public async Task A_late_run_cannot_overwrite_the_newer_run_that_now_owns_the_job()
    {
        var job = (await bed.Submit()).Job!;
        var old = await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());
        await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });
        await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());   // a new run is working on it now

        var published = await bed.UseAsync(s =>
            s.GetRequiredService<JobRunner>().FinishAsync(old!.JobId, old.Generation, JobOutcome.Success(), "late output"));

        Assert.False(published);
        var current = bed.Load(job.Id);
        Assert.Equal(JobState.Running, current.State);   // still the new run's job
        Assert.Null(current.Log);                         // and the late output was not written
    }

    [Fact]
    public async Task Running_past_the_time_limit_fails_the_job()
    {
        handler.Behaviour = async (_, cancellation) =>
        {
            await Task.Delay(Timeout.Infinite, cancellation);
            return JobOutcome.Success();
        };
        var job = (await bed.Submit()).Job!;

        await RunNext(timeout: TimeSpan.FromMilliseconds(300));

        var failed = bed.Load(job.Id);
        Assert.Equal(JobState.Failed, failed.State);
        Assert.Equal("Processing did not finish. No new completed export is available.", failed.Error);   // ERR-009
    }

    [Fact]
    public void The_default_time_limit_is_900_seconds()
    {
        Assert.Equal(TimeSpan.FromSeconds(900), bed.Use(s => s.GetRequiredService<JobRunner>().Timeout));
    }

    [Fact]
    public async Task A_recoverable_failure_is_retried_once_and_the_first_failure_is_kept()
    {
        handler.Behaviour = (_, _) => Task.FromResult(JobOutcome.Failure("Temporary problem.", retryable: true));
        var job = (await bed.Submit()).Job!;

        await RunNext();
        var afterFirst = bed.Load(job.Id);
        await RunNext();
        var afterSecond = bed.Load(job.Id);

        Assert.Equal((JobState.Queued, "Temporary problem."), (afterFirst.State, afterFirst.Error));
        Assert.Equal((JobState.Failed, 2), (afterSecond.State, afterSecond.Attempts));
        Assert.False(await RunNext());   // never a third attempt
        Assert.Equal(2, handler.Runs);
    }

    [Fact]
    public async Task Invalid_input_is_never_retried()
    {
        handler.Behaviour = (_, _) => Task.FromResult(JobOutcome.Failure("This recording is outside the supported format.", retryable: false));
        var job = (await bed.Submit()).Job!;

        await RunNext();

        Assert.Equal(JobState.Failed, bed.Load(job.Id).State);
        Assert.False(await RunNext());
    }

    [Fact]
    public async Task A_crashing_handler_fails_safely_without_leaking_its_message()
    {
        handler.Behaviour = (_, _) => throw new IOException(@"C:\Users\Helena\secret\path.mp4 is locked");
        var job = (await bed.Submit()).Job!;

        await RunNext();

        var failed = bed.Load(job.Id);
        Assert.Equal(JobState.Failed, failed.State);
        Assert.DoesNotContain("secret", failed.Error);
        Assert.DoesNotContain("secret", failed.Log ?? "");
    }

    [Fact]
    public async Task A_job_type_without_a_handler_fails_instead_of_hanging()
    {
        var job = (await bed.Submit(JobType.Render)).Job!;

        await RunNext();

        Assert.Equal(JobState.Failed, bed.Load(job.Id).State);
    }

    [Fact]
    public async Task After_a_crash_a_running_job_is_requeued_once_under_a_new_generation()
    {
        var job = (await bed.Submit()).Job!;
        var claim = await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());

        await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });

        var recovered = bed.Load(job.Id);
        Assert.Equal(JobState.Queued, recovered.State);
        Assert.True(recovered.Generation > claim!.Generation);
    }

    [Fact]
    public async Task After_a_second_crash_the_job_fails_instead_of_looping()
    {
        var job = (await bed.Submit()).Job!;
        for (var crash = 0; crash < 2; crash++)
        {
            await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());
            await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });
        }

        Assert.Equal(JobState.Failed, bed.Load(job.Id).State);
    }

    [Fact]
    public async Task After_a_crash_a_job_waiting_to_be_cancelled_is_cancelled()
    {
        var job = (await bed.Submit()).Job!;
        await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());
        await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));

        await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });

        Assert.Equal(JobState.Cancelled, bed.Load(job.Id).State);
    }
}
