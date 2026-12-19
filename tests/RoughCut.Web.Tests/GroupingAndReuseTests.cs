using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// 2026-12 backend audit. Issue 2: confirming or removing a section changes what repeated-take suggestions compare,
// so it is a plan change like any other (F-005): it revokes approval and a form loaded before it cannot approve.
// Issue 3: a finished job is reused for the same input only while its result is still the current one.
public sealed class GroupingAndReuseTests
{
    const string Changed = "This project changed. Review the current version.";

    readonly TestApp app = new(services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
    string owner = "";
    Guid project;

    [SetUp]
    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync("owner", "Correct-horse-9");
        project = Guid.NewGuid();
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "lesson.mp4", Sha256 = new string('a', 64), DurationMs = 6000 });
            db.SaveChanges();
        });
    }

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    async Task<T> Use<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider);
    }

    Task<PlanView> Plan() => Use(async s => (await s.GetRequiredService<PlanService>().CurrentAsync(owner, project))!);

    Task<ApprovalResult> Approve(PlanView plan) =>
        Use(s => s.GetRequiredService<PlanService>().ApproveAsync(owner, project, plan.Revision, plan.Digest, reviewed: true));

    Task<SectionResult> Confirm(long start) => Use(s => s.GetRequiredService<SectionService>()
        .ConfirmAsync(owner, project, [new PlanRange(start, start + 500), new PlanRange(start + 1000, start + 1500)]));

    // ---- issue 2 -------------------------------------------------------------------------------------

    [Test]
    public async Task A_plan_page_loaded_before_a_section_was_confirmed_cannot_approve()
    {
        var loaded = await Plan();
        Assert.That((await Confirm(0)).Error, Is.Null);

        var result = await Approve(loaded);

        Assert.That(result.Error, Is.EqualTo(Changed));
        app.WithDb(db => Assert.That(db.Approvals, Is.Empty));
    }

    [Test]
    public async Task Confirming_a_section_revokes_the_approval()
    {
        Assert.That((await Approve(await Plan())).Error, Is.Null);

        Assert.That((await Confirm(0)).Error, Is.Null);

        Assert.That((await Plan()).Approval, Is.EqualTo(ApprovalState.Revoked));
    }

    [Test]
    public async Task Removing_a_section_revokes_the_approval_even_without_suggestions()
    {
        var section = (await Confirm(0)).SectionId!.Value;
        Assert.That((await Approve(await Plan())).Error, Is.Null);

        Assert.That(await Use(s => s.GetRequiredService<SectionService>().RemoveAsync(owner, project, section)), Is.Null);

        Assert.That((await Plan()).Approval, Is.EqualTo(ApprovalState.Revoked));
    }

    [Test]
    public async Task The_plan_can_be_approved_again_after_the_grouping_changed()
    {
        Assert.That((await Approve(await Plan())).Error, Is.Null);
        Assert.That((await Confirm(0)).Error, Is.Null);

        var again = await Approve(await Plan());

        Assert.That(again.Error, Is.Null);
        Assert.That((await Plan()).Approval, Is.EqualTo(ApprovalState.Approved));
    }

    // ---- issue 3 -------------------------------------------------------------------------------------

    static readonly DetectorSettings A = new(-40, 1500, 300);
    static readonly DetectorSettings B = new(-35, 1500, 300);

    // A finished analysis job and the run it published.
    Guid FinishedAnalysis(DetectorSettings settings, int number)
    {
        var job = Guid.NewGuid();
        var sections = Use(s => AnalysisRequest.SectionsAsync(s.GetRequiredService<ApplicationDbContext>(), project, default)).GetAwaiter().GetResult();
        app.WithDb(db =>
        {
            db.Jobs.Add(new JobRecord { Id = job, ProjectId = project, OwnerId = owner, Type = JobType.Analyze, State = JobState.Succeeded,
                RequestKey = new AnalysisRequest(new string('a', 64), settings, null, sections).Key });
            db.AnalysisRuns.Add(new AnalysisRun { ProjectId = project, Number = number, JobId = job,
                ThresholdDbfs = settings.ThresholdDbfs, MinimumMs = settings.MinimumMs, HandleMs = settings.HandleMs });
            db.SaveChanges();
        });
        return job;
    }

    Task<SubmitResult> Analyze(DetectorSettings settings) =>
        Use(s => s.GetRequiredService<AnalysisService>().RequestAsync(owner, project, settings));

    [Test]
    public async Task Asking_again_for_the_current_analysis_returns_its_job()
    {
        // Arrange
        var a = FinishedAnalysis(A, 1);

        // Act and assert
        Assert.That((await Analyze(A)).Job!.Id, Is.EqualTo(a));
    }

    [Test]
    public async Task Going_back_to_earlier_settings_analyses_again_instead_of_returning_the_replaced_run()
    {
        // Arrange
        FinishedAnalysis(A, 1);
        FinishedAnalysis(B, 2);   // B replaced A's suggestions

        // Act
        var again = (await Analyze(A)).Job!;

        // Assert
        Assert.That(again.State, Is.EqualTo(JobState.Queued));   // a new run, so A's suggestions become current again
        app.WithDb(db => Assert.That(db.Jobs.Count(), Is.EqualTo(3)));
    }

    [Test]
    public async Task A_render_of_an_earlier_approval_of_the_same_plan_is_not_reused_for_a_new_one()
    {
        var plan = await Plan();
        var first = (await Approve(plan)).ApprovalId!.Value;
        var oldJob = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.Jobs.Add(new JobRecord { Id = oldJob, ProjectId = project, OwnerId = owner, Type = JobType.Render, State = JobState.Succeeded,
                RequestKey = ExportService.RequestKey(plan.Digest) });
            db.Exports.Add(new ExportRecord { ProjectId = project, JobId = oldJob, ApprovalId = first, Digest = plan.Digest,
                PlanRevision = plan.Revision, Folder = Path.Combine(app.Root, "exports", oldJob.ToString("N")) });
            db.Approvals.Single(a => a.Id == first).RevokedAtUtc = DateTime.UtcNow;   // for example revoked in an older version
            db.SaveChanges();
        });
        var second = (await Approve(await Plan())).ApprovalId!.Value;
        Assert.That(second, Is.Not.EqualTo(first));

        var submitted = await Use(s => s.GetRequiredService<ExportService>().RequestAsync(owner, project, second));

        Assert.That(submitted.Error, Is.Null);
        Assert.That(submitted.Job!.Id, Is.Not.EqualTo(oldJob));   // its export belongs to the revoked approval and is never offered
        Assert.That(submitted.Job.State, Is.EqualTo(JobState.Queued));
    }
}
