using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// 2026-12 backend audit, issue 4: a publication that fails part way (a file move, a constraint, a crash in the
// publish step) must still end the job, save none of the run's results, and discard its staged files (BR-006).
public sealed class JobPublicationTests : IDisposable
{
    const string DidNotFinish = "Processing did not finish. No new completed export is available.";

    readonly TestHandler handler = new();
    readonly JobTestBed bed;
    readonly ActiveRuns active;

    public JobPublicationTests()
    {
        bed = new JobTestBed(handler);
        active = bed.Services.GetRequiredService<ActiveRuns>();
    }

    public void Dispose() => bed.Dispose();

    Task<bool> RunNext() => bed.UseAsync(s => s.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None));

    int Events() => bed.Use(s => s.GetRequiredService<ApplicationDbContext>().Events.Count());

    string Title() => bed.Use(s => s.GetRequiredService<ApplicationDbContext>().Projects.Single(p => p.Id == bed.Project).Title);

    // Adds a result row and changes an existing row, like a real publish (supersede, revoke), then fails.
    JobOutcome Publishing(Func<ApplicationDbContext, Task> then, Action discarded) => JobOutcome.Success(async db =>
    {
        db.Events.Add(new AppEvent { Kind = EventKind.AnalysisCompleted, ProjectId = bed.Project });
        db.Projects.Single(p => p.Id == bed.Project).Title = "Changed by the run";
        await then(db);
    }, discard: () => { discarded(); return Task.CompletedTask; });

    [Test]
    public async Task A_publish_step_that_throws_fails_the_job_and_discards_its_files()
    {
        var discarded = 0;
        handler.Behaviour = (_, _) => Task.FromResult(Publishing(_ => throw new IOException("move failed"), () => discarded++));
        var job = (await bed.Submit()).Job!;

        Assert.That(await RunNext(), Is.True);   // the worker pass itself does not fail

        var finished = bed.Load(job.Id);
        Assert.That(finished.State, Is.EqualTo(JobState.Failed));
        Assert.That(finished.Error, Is.EqualTo(DidNotFinish));
        Assert.That(finished.FinishedAtUtc, Is.Not.Null);
        Assert.That(discarded, Is.EqualTo(1));
        Assert.That(Events(), Is.EqualTo(0));
        Assert.That(Title(), Is.EqualTo("Lesson"));
        Assert.That(active.Busy(job.Id), Is.False);
    }

    [Test]
    public async Task A_save_that_breaks_a_constraint_fails_the_job_and_discards_its_files()
    {
        var discarded = 0;
        handler.Behaviour = (_, _) => Task.FromResult(Publishing(db =>
        {
            // A result for a project that does not exist: the foreign key refuses the whole save.
            db.Sections.Add(new TakeSection { ProjectId = Guid.NewGuid() });
            return Task.CompletedTask;
        }, () => discarded++));
        var job = (await bed.Submit()).Job!;

        Assert.That(await RunNext(), Is.True);

        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Failed));
        Assert.That(discarded, Is.EqualTo(1));
        Assert.That(Events(), Is.EqualTo(0));
        Assert.That(Title(), Is.EqualTo("Lesson"));
    }

    [Test]
    public async Task A_refused_publish_keeps_rows_it_changed_unchanged_too()
    {
        // Arrange
        handler.Behaviour = (_, _) => Task.FromResult(Publishing(
            _ => throw new PublishRefusedException("This project changed. Review the current version."), () => { }));
        var job = (await bed.Submit()).Job!;

        // Act
        await RunNext();

        // Assert
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Failed));
        Assert.That(Events(), Is.EqualTo(0));
        Assert.That(Title(), Is.EqualTo("Lesson"));   // a modified row is part of the run's results as much as an added one
    }

    [Test]
    public async Task A_failed_publication_cannot_be_overwritten_by_a_late_cancel()
    {
        // Arrange
        handler.Behaviour = (_, _) => Task.FromResult(Publishing(_ => throw new IOException("move failed"), () => { }));
        var job = (await bed.Submit()).Job!;
        await RunNext();

        // Act
        var cancelled = await bed.UseAsync(s => s.GetRequiredService<JobQueue>().CancelAsync("owner-1", job.Id));

        // Assert
        Assert.That(cancelled!.State, Is.EqualTo(JobState.Failed));
        Assert.That(bed.Load(job.Id).State, Is.EqualTo(JobState.Failed));
    }
}
