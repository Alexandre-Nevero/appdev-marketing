using System.Diagnostics;
using Moq;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// FRD F-007, Â§4, Q:jobs and Q:recovery: running, fencing, cancelling, timing out, retrying and recovering jobs.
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

    [Test]
    public async Task With_nothing_queued_there_is_nothing_to_run()
    {
        Assert.That(await RunNext(), Is.False);
        Assert.That(handler.Runs, Is.EqualTo(0));
    }

    [Test]
    public async Task A_successful_run_ends_succeeded_with_its_stage_and_log()
    {
        handler.Behaviour = async (run, _) =>
        {
            await run.ReportAsync("Transcribing", 1_500);
            run.Log.Append("tool output line");
            return JobOutcome.Success();
        };
        var job = (await bed.Submit()).Job!;

        Assert.That(await RunNext(), Is.True);

        var done = bed.Load(job.Id);
        Assert.That(done.State, Is.EqualTo(JobState.Succeeded));
        Assert.That((done.Stage, done.ProcessedMs), Is.EqualTo(("Transcribing", 1_500L)));
        Assert.That(done.Log, Is.EqualTo("tool output line\n"));
        Assert.That((done.Attempts, done.Generation), Is.EqualTo((1, 1)));
        Assert.That(done.FinishedAtUtc, Is.Not.Null);
    }

    // A result a handler wants saved, for example a transcript. Here: one event row.
    Func<ApplicationDbContext, Task> PublishEvent() => db =>
    {
        db.Events.Add(new AppEvent { Kind = EventKind.AnalysisCompleted, ProjectId = bed.Project });
        return Task.CompletedTask;
    };

    int Events() => bed.Use(s => s.GetRequiredService<ApplicationDbContext>().Events.Count());

    [Test]
    public async Task A_successful_run_saves_its_results_together_with_success()
    {
        // Arrange
        handler.Behaviour = (_, _) => Task.FromResult(JobOutcome.Success(PublishEvent()));
        var job = (await bed.Submit()).Job!;

        // Act
        await RunNext();

        // Assert
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Succeeded));
        Assert.That(Events(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_run_cancelled_while_it_worked_saves_none_of_its_results()
    {
        // Arrange
        var job = (await bed.Submit()).Job!;
        handler.Behaviour = async (_, _) =>
        {
            await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));
            return JobOutcome.Success(PublishEvent());
        };

        // Act
        await RunNext();

        // Assert
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Cancelled));
        Assert.That(Events(), Is.EqualTo(0));
    }

    [Test]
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
        Assert.That(finished.State, Is.EqualTo(JobState.Failed));
        Assert.That(finished.Error, Is.EqualTo("This project changed. Review the current version."));
        Assert.That(Events(), Is.EqualTo(0));
    }

    [Test]
    public async Task A_run_whose_project_started_deleting_publishes_nothing()
    {
        // Arrange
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

        // Act
        await RunNext();

        // Assert
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Cancelled));
        Assert.That(Events(), Is.EqualTo(0));
    }

    [Test]
    public async Task Staged_results_are_discarded_when_they_are_not_published()
    {
        // Arrange
        var discarded = 0;
        var job = (await bed.Submit()).Job!;
        handler.Behaviour = async (_, _) =>
        {
            await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));
            return JobOutcome.Success(PublishEvent(), discard: () => { discarded++; return Task.CompletedTask; });
        };

        // Act
        await RunNext();

        // Assert
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Cancelled));
        Assert.That(discarded, Is.EqualTo(1));
    }

    [Test]
    public async Task Published_results_are_not_discarded()
    {
        // Arrange
        var discarded = 0;
        handler.Behaviour = (_, _) => Task.FromResult(
            JobOutcome.Success(PublishEvent(), discard: () => { discarded++; return Task.CompletedTask; }));
        await bed.Submit();

        // Act
        await RunNext();

        // Assert
        Assert.That(discarded, Is.EqualTo(0));
        Assert.That(Events(), Is.EqualTo(1));
    }

    [Test]
    public async Task The_job_is_marked_running_before_the_handler_starts()
    {
        // Arrange
        JobState? seen = null;
        var job = (await bed.Submit()).Job!;
        handler.Behaviour = (run, _) =>
        {
            seen = bed.Load(run.JobId).State;
            return Task.FromResult(JobOutcome.Success());
        };

        // Act
        await RunNext();

        // Assert
        Assert.That(seen, Is.EqualTo(JobState.Running));
    }

    [Test]
    public async Task Jobs_run_oldest_first()
    {
        // Arrange
        var first = (await bed.Submit(key: "1")).Job!;
        await bed.Submit(key: "2");
        Guid? ran = null;
        handler.Behaviour = (run, _) => { ran ??= run.JobId; return Task.FromResult(JobOutcome.Success()); };

        // Act
        await RunNext();

        // Assert
        Assert.That(ran, Is.EqualTo(first.Id));
    }

    [Test]
    public async Task Cancelling_while_running_stops_the_handler_within_five_seconds_and_publishes_nothing()
    {
        // Arrange
        handler.Behaviour = async (_, cancellation) =>
        {
            await Task.Delay(Timeout.Infinite, cancellation);   // a tool that would run forever
            return JobOutcome.Success();
        };
        var job = (await bed.Submit()).Job!;
        var running = RunNext();
        await handler.Started.Task;

        // Act
        var clock = Stopwatch.StartNew();
        await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));
        await running.WaitAsync(TimeSpan.FromSeconds(5));

        // Assert
        Assert.That(clock.Elapsed < TimeSpan.FromSeconds(5), Is.True, $"took {clock.Elapsed}");
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Cancelled));
    }

    [Test]
    public async Task A_handler_that_finishes_after_cancel_still_cannot_publish()
    {
        // Arrange
        var job = (await bed.Submit()).Job!;
        handler.Behaviour = async (_, _) =>
        {
            // Cancelled while it was busy, but it ignores the token and reports success anyway.
            await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));
            return JobOutcome.Success();
        };

        // Act
        await RunNext();

        // Assert
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Cancelled));
    }

    [Test]
    public async Task A_late_run_from_an_older_generation_cannot_publish()
    {
        // Arrange
        var job = (await bed.Submit()).Job!;
        var claim = await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());
        // The app restarted meanwhile and recovery handed the job to a new generation.
        await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });

        // Act
        var published = await bed.UseAsync(s =>
            s.GetRequiredService<JobRunner>().FinishAsync(claim!.JobId, claim.Generation, JobOutcome.Success(), "late"));

        // Assert
        Assert.That(published, Is.False);
        Assert.That(bed.Load(job.Id).State, Is.Not.EqualTo(JobState.Succeeded));
    }

    [Test]
    public async Task A_late_run_cannot_overwrite_the_newer_run_that_now_owns_the_job()
    {
        // Arrange
        var job = (await bed.Submit()).Job!;
        var old = await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());
        await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });
        await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());   // a new run is working on it now

        // Act
        var published = await bed.UseAsync(s =>
            s.GetRequiredService<JobRunner>().FinishAsync(old!.JobId, old.Generation, JobOutcome.Success(), "late output"));

        // Assert
        Assert.That(published, Is.False);
        var current = bed.Load(job.Id);
        Assert.That(current.State, Is.EqualTo(JobState.Running));   // still the new run's job
        Assert.That(current.Log, Is.Null);                         // and the late output was not written
    }

    [Test]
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
        Assert.That(failed.State, Is.EqualTo(JobState.Failed));
        Assert.That(failed.Error, Is.EqualTo("Processing did not finish. No new completed export is available."));   // ERR-009
    }

    [Test]
    public void The_default_time_limit_is_900_seconds()
    {
        Assert.That(bed.Use(s => s.GetRequiredService<JobRunner>().Timeout), Is.EqualTo(TimeSpan.FromSeconds(900)));
    }

    [Test]
    public async Task A_recoverable_failure_is_retried_once_and_the_first_failure_is_kept()
    {
        // Arrange
        handler.Behaviour = (_, _) => Task.FromResult(JobOutcome.Failure("Temporary problem.", retryable: true));
        var job = (await bed.Submit()).Job!;

        // Act
        await RunNext();
        var afterFirst = bed.Load(job.Id);
        await RunNext();
        var afterSecond = bed.Load(job.Id);

        // Assert
        Assert.That((afterFirst.State, afterFirst.Error), Is.EqualTo((JobState.Queued, "Temporary problem.")));
        Assert.That((afterSecond.State, afterSecond.Attempts), Is.EqualTo((JobState.Failed, 2)));
        Assert.That(await RunNext(), Is.False);   // never a third attempt
        Assert.That(handler.Runs, Is.EqualTo(2));
    }

    [Test]
    public async Task Invalid_input_is_never_retried()
    {
        // Arrange
        handler.Behaviour = (_, _) => Task.FromResult(JobOutcome.Failure("This recording is outside the supported format.", retryable: false));
        var job = (await bed.Submit()).Job!;

        // Act
        await RunNext();

        // Assert
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Failed));
        Assert.That(await RunNext(), Is.False);
    }

    [Test]
    public async Task A_crashing_handler_fails_safely_without_leaking_its_message()
    {
        handler.Behaviour = (_, _) => throw new IOException(@"C:\Users\Helena\secret\path.mp4 is locked");
        var job = (await bed.Submit()).Job!;

        await RunNext();

        var failed = bed.Load(job.Id);
        Assert.That(failed.State, Is.EqualTo(JobState.Failed));
        Assert.That(failed.Error, Does.Not.Contain("secret"));
        Assert.That(failed.Log ?? "", Does.Not.Contain("secret"));
    }

    [Test]
    public async Task A_job_type_without_a_handler_fails_instead_of_hanging()
    {
        // Arrange
        var job = (await bed.Submit(JobType.Render)).Job!;

        // Act
        await RunNext();

        // Assert
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Failed));
    }

    [Test]
    public async Task After_a_crash_a_running_job_is_requeued_once_under_a_new_generation()
    {
        var job = (await bed.Submit()).Job!;
        var claim = await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());

        await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });

        var recovered = bed.Load(job.Id);
        Assert.That(recovered.State, Is.EqualTo(JobState.Queued));
        Assert.That(recovered.Generation > claim!.Generation, Is.True);
    }

    [Test]
    public async Task After_a_second_crash_the_job_fails_instead_of_looping()
    {
        var job = (await bed.Submit()).Job!;
        for (var crash = 0; crash < 2; crash++)
        {
            await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());
            await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });
        }

        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Failed));
    }

    [Test]
    public async Task After_a_crash_a_job_waiting_to_be_cancelled_is_cancelled()
    {
        // Arrange
        var job = (await bed.Submit()).Job!;
        await bed.UseAsync(s => s.GetRequiredService<JobRunner>().ClaimNextAsync());
        await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));

        // Act
        await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });

        // Assert
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Cancelled));
    }

    // Moq stands in for the real IJobHandler interface: the runner must call the handler for the job it claimed,
    // exactly once, and never for a job that was cancelled before it started.
    [Test]
    public async Task A_queued_job_is_handed_to_its_handler_exactly_once()
    {
        // Arrange
        var handler = new Mock<IJobHandler>();
        handler.Setup(h => h.Type).Returns(JobType.Transcribe);
        handler.Setup(h => h.RunAsync(It.IsAny<JobRun>(), It.IsAny<CancellationToken>())).ReturnsAsync(JobOutcome.Success());
        using var ownBed = new JobTestBed(handler.Object);
        var job = (await ownBed.Submit()).Job!;

        // Act
        var ran = await ownBed.UseAsync(s => s.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None));

        // Assert
        Assert.That(ran, Is.True);
        handler.Verify(h => h.RunAsync(It.Is<JobRun>(r => r.JobId == job.Id), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(ownBed.Load(job.Id).State, Is.EqualTo(JobState.Succeeded));
    }

    [Test]
    public async Task A_job_cancelled_before_it_runs_never_invokes_its_handler()
    {
        // Arrange
        var handler = new Mock<IJobHandler>();
        handler.Setup(h => h.Type).Returns(JobType.Transcribe);
        using var ownBed = new JobTestBed(handler.Object);
        var job = (await ownBed.Submit()).Job!;
        await ownBed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));

        // Act
        var ran = await ownBed.UseAsync(s => s.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None));

        // Assert
        Assert.That(ran, Is.False);
        handler.Verify(h => h.RunAsync(It.IsAny<JobRun>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
