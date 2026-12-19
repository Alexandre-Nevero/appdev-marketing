using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// F-008 delete and cleanup: US-010, TC-008. Files are seeded in the app's private storage; a test handler
// stands in for a running tool so the race with a live job can be controlled.
public sealed class DeletionTests
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    const string NotYours = "Sign in or open a project you own.";
    const string CleanupBlocked = "Access is blocked, but cleanup is not finished. Retry cleanup.";

    readonly TestHandler handler = new(JobType.Transcribe);
    TestApp app = null!;
    string owner = "";
    string root = "";
    Guid project;
    Guid oldJob;

    [SetUp]
    public async Task InitializeAsync()
    {
        app = new TestApp(services => services.AddSingleton<IJobHandler>(handler));
        await app.CreateOwnerAsync(Email, Password);
        app.WithDb(db => owner = db.Users.Single().Id);
        root = app.Services.GetRequiredService<PrivateStorage>().Root;
        project = Seed();
    }

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    string Original => Path.Combine(root, "sources", project.ToString("N"), "original.mp4");
    string ExportFolder => Path.Combine(root, "exports", oldJob.ToString("N"));
    string WorkFolder => Path.Combine(root, "jobs", oldJob.ToString("N"));
    string StagingFolder => Path.Combine(root, "exports", ".staging", oldJob.ToString("N"));

    // A project with everything F-001 to F-006 leave behind: original, transcript, plan, approval, finished
    // job and its export, plus a leftover work and staging folder of that job.
    Guid Seed()
    {
        var id = Guid.NewGuid();
        oldJob = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.Projects.Add(new Project { Id = id, OwnerId = owner, Title = "Private lesson title", State = SourceState.Ready });
            db.Sources.Add(new Source
            {
                ProjectId = id, DisplayName = "private-name.mp4", Sha256 = new string('a', 64), DurationMs = 6000,
                StoredPath = Path.Combine(root, "sources", id.ToString("N"), "original.mp4"),
            });
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = id, Number = 1, Tool = "whisper.cpp", Model = "m", Language = "en", Timing = "approximate",
                Lines = [new TranscriptLine { Index = 0, StartMs = 0, EndMs = 1000, Available = true, RawText = "secret words", Text = "secret words" }],
            });
            db.PlanRevisions.Add(new PlanRevision { ProjectId = id, Number = 1, Removed = [new PlanCut { StartMs = 1000, EndMs = 2000 }] });
            var approval = new Approval { ProjectId = id, PlanRevision = 1, Digest = "d", Snapshot = "{}", ApproverId = owner };
            db.Approvals.Add(approval);
            db.Jobs.Add(new JobRecord
            {
                Id = oldJob, ProjectId = id, OwnerId = owner, Type = JobType.Render, RequestKey = "render:d",
                State = JobState.Succeeded, Log = "C:\\private\\path",
            });
            db.Exports.Add(new ExportRecord
            {
                ProjectId = id, JobId = oldJob, ApprovalId = approval.Id, PlanRevision = 1, Digest = "d", OutputMs = 5000,
                Folder = Path.Combine(root, "exports", oldJob.ToString("N")),
            });
            db.Sections.Add(new TakeSection { ProjectId = id, Takes = [new ConfirmedTake { StartMs = 0, EndMs = 1000 }] });
            db.AnalysisRuns.Add(new AnalysisRun
            {
                ProjectId = id, Number = 1, Candidates = [new Candidate { ProjectId = id, Kind = CandidateKind.Repeat, EarlierText = "secret words" }],
            });
            db.SaveChanges();
        });
        var original = Path.Combine(root, "sources", id.ToString("N"), "original.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(original)!);
        File.WriteAllText(original, "original bytes");
        foreach (var folder in new[] { Path.Combine(root, "exports", oldJob.ToString("N")), Path.Combine(root, "jobs", oldJob.ToString("N")),
                     Path.Combine(root, "exports", ".staging", oldJob.ToString("N")) })
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "file.bin"), "media");
        }
        return id;
    }

    async Task<T> Use<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider);
    }

    Task<DeletionResult> Delete(string? who = null, TimeSpan? grace = null) => Use(s =>
    {
        var deletion = s.GetRequiredService<ProjectDeletion>();
        if (grace is { } g) deletion.WorkerGrace = g;
        return deletion.DeleteAsync(who ?? owner, project);
    });

    Project Row()
    {
        Project p = null!;
        app.WithDb(db => p = db.Projects.AsNoTracking().Single(x => x.Id == project));
        return p;
    }

    bool RowExists()
    {
        var exists = true;
        app.WithDb(db => exists = db.Projects.AsNoTracking().Any(x => x.Id == project));
        return exists;
    }

    void AssertNoPrivateRowsLeft() => app.WithDb(db =>
    {
        Assert.That(db.Sources.Where(s => s.ProjectId == project), Is.Empty);
        Assert.That(db.TranscriptRevisions.Where(r => r.ProjectId == project), Is.Empty);
        Assert.That(db.Set<TranscriptLine>(), Is.Empty);
        Assert.That(db.PlanRevisions.Where(r => r.ProjectId == project), Is.Empty);
        Assert.That(db.Approvals.Where(a => a.ProjectId == project), Is.Empty);
        Assert.That(db.Exports.Where(e => e.ProjectId == project), Is.Empty);
        Assert.That(db.Jobs.Where(j => j.ProjectId == project), Is.Empty);
        Assert.That(db.Sections.Where(s => s.ProjectId == project), Is.Empty);
        Assert.That(db.Candidates.Where(c => c.ProjectId == project), Is.Empty);
        Assert.That(db.AnalysisRuns.Where(r => r.ProjectId == project), Is.Empty);
    });

    // ---- full cleanup -------------------------------------------------------------------------

    [Test]
    public async Task Deleting_removes_every_managed_file_and_every_row_including_the_project()
    {
        // Arrange: the fixture holds one project with an original, a work folder, staging, an export and its rows.

        // Act
        var result = await Delete();

        // Assert

        Assert.That(result.State, Is.EqualTo(ProjectLifecycle.Deleted));
        Assert.That(result.Error, Is.Null);
        Assert.That(File.Exists(Original), Is.False);
        Assert.That(Directory.Exists(Path.GetDirectoryName(Original)), Is.False);   // its private folder goes too
        Assert.That(Directory.Exists(ExportFolder), Is.False);
        Assert.That(Directory.Exists(WorkFolder), Is.False);
        Assert.That(Directory.Exists(StagingFolder), Is.False);
        AssertNoPrivateRowsLeft();
        Assert.That(RowExists(), Is.False);   // hard delete: the Projects row is gone too, as SSMS shows
        app.WithDb(db => Expect.Some(db.Events, e => e.Kind == EventKind.CleanupCompleted && e.ProjectId == project));
    }

    [Test]
    public async Task A_deleted_project_is_no_longer_listed()
    {
        // Arrange
        await Delete();

        // Act
        var projects = await Use(s => s.GetRequiredService<ProjectList>().ForOwnerAsync(owner));

        // Assert
        Assert.That(projects, Is.Empty);
    }

    [Test]
    public async Task Deleting_again_finds_nothing_and_changes_nothing()
    {
        // Arrange
        await Delete();

        // Act
        var again = await Delete();

        // Assert: the project no longer exists, so it is treated like any project that is not the owner's.
        Assert.That(again.State, Is.Null);
        Assert.That(again.Error, Is.EqualTo(NotYours));
        Assert.That(RowExists(), Is.False);
    }

    [Test]
    public async Task Another_owner_cannot_delete_or_learn_anything()
    {
        // Arrange
        app.WithDb(db =>
        {
            db.Users.Add(new IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            db.SaveChanges();
        });

        // Act
        var result = await Delete(who: "someone-else");

        // Assert
        Assert.That(result.Error, Is.EqualTo(NotYours));
        Assert.That(result.State, Is.Null);
        Assert.That(Row().Lifecycle, Is.EqualTo(ProjectLifecycle.Active));
        Assert.That(File.Exists(Original), Is.True);
    }

    // ---- honest, retryable failure -------------------------------------------------------------

    [Test]
    public async Task A_file_that_cannot_be_removed_leaves_access_blocked_and_cleanup_retryable()
    {
        Guid? exportId = null;
        app.WithDb(db => exportId = db.Exports.Single().Id);
        DeletionResult failed;
        using (File.Open(Original, FileMode.Open, FileAccess.Read, FileShare.None))   // something else holds the file
        {
            failed = await Delete();

            // Access is blocked at once, even though cleanup is not finished.
            Assert.That(await Use(s => s.GetRequiredService<PlanService>().CurrentAsync(owner, project)), Is.Null);
            Assert.That((await Use(s => s.GetRequiredService<ExportService>().FileAsync(owner, exportId!.Value, ExportFileKind.Video))).Error, Is.EqualTo(NotYours));
            Assert.That((await Use(s => s.GetRequiredService<JobQueue>().SubmitAsync(owner, project, JobType.Transcribe, "again"))).Error, Is.Not.Null);
            Assert.That(await Use(s => s.GetRequiredService<ProjectList>().ForOwnerAsync(owner)), Is.Empty);
            Assert.That(await Use(s => s.GetRequiredService<Transcription.TranscriptService>().CurrentAsync(owner, project)), Is.Null);
            Assert.That(await Use(s => s.GetRequiredService<Analysis.SectionService>().ListAsync(owner, project)), Is.Empty);
            Assert.That((await Use(s => s.GetRequiredService<Analysis.AnalysisService>()
                .RequestAsync(owner, project, Analysis.DetectorSettings.Default))).Error, Is.EqualTo(NotYours));
            var client = await app.SignedInClientAsync(Email, Password);
            Assert.That((await client.GetAsync($"/Projects/{project}/source")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }

        Assert.That(failed.State, Is.EqualTo(ProjectLifecycle.CleanupFailed));
        Assert.That(failed.Error, Is.EqualTo(CleanupBlocked));
        Assert.That(Row().Lifecycle, Is.EqualTo(ProjectLifecycle.CleanupFailed));   // never reported as deleted
        app.WithDb(db => Expect.Some(db.Events, e => e.Kind == EventKind.CleanupFailed && e.ProjectId == project));
        Expect.Some(await Use(s => s.GetRequiredService<ProjectDeletion>().UnfinishedAsync(owner)), d => d.ProjectId == project && d.State == ProjectLifecycle.CleanupFailed);

        var retried = await Delete();

        Assert.That(retried.State, Is.EqualTo(ProjectLifecycle.Deleted));
        Assert.That(File.Exists(Original), Is.False);
        AssertNoPrivateRowsLeft();
        Assert.That(await Use(s => s.GetRequiredService<ProjectDeletion>().UnfinishedAsync(owner)), Is.Empty);
    }

    // ---- live jobs ----------------------------------------------------------------------------

    [Test]
    public async Task A_queued_job_is_cancelled()
    {
        // Arrange
        app.Dispose();
        app = new TestApp(services =>
        {
            services.AddSingleton<IJobHandler>(handler);
            services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker)));
        });
        await app.CreateOwnerAsync(Email, Password);
        app.WithDb(db => owner = db.Users.Single().Id);
        root = app.Services.GetRequiredService<PrivateStorage>().Root;
        project = Seed();
        var queued = (await Use(s => s.GetRequiredService<JobQueue>().SubmitAsync(owner, project, JobType.Transcribe, "t"))).Job!;
        JobState? seen = null;

        // Act
        var result = await Use(async s =>
        {
            var deletion = s.GetRequiredService<ProjectDeletion>();
            deletion.Observe = () => app.WithDb(db => seen = db.Jobs.AsNoTracking().Single(j => j.Id == queued.Id).State);
            return await deletion.DeleteAsync(owner, project);
        });

        // Assert
        Assert.That(seen, Is.EqualTo(JobState.Cancelled));   // cancelled before any file was touched
        Assert.That(result.State, Is.EqualTo(ProjectLifecycle.Deleted));
    }

    [Test]
    public async Task A_running_job_is_stopped_before_files_are_removed()
    {
        // Arrange
        handler.Behaviour = async (run, cancellation) =>
        {
            await Task.Delay(Timeout.Infinite, cancellation);   // a tool that stops when cancelled
            return JobOutcome.Success();
        };
        var job = (await Use(s => s.GetRequiredService<JobQueue>().SubmitAsync(owner, project, JobType.Transcribe, "t"))).Job!;
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Act
        var result = await Delete();

        // Assert
        Assert.That(result.State, Is.EqualTo(ProjectLifecycle.Deleted));
        Assert.That(app.Services.GetRequiredService<ActiveRuns>().ForProject(project), Is.Empty);
    }

    [Test]
    public async Task A_job_that_will_not_stop_is_reported_and_can_never_publish()
    {
        var release = new TaskCompletionSource();
        var discarded = false;
        handler.Behaviour = async (run, _) =>
        {
            await release.Task;   // ignores cancellation, like a tool that hangs
            return JobOutcome.Success(
                publish: db => { db.Events.Add(new AppEvent { Kind = EventKind.AnalysisCompleted, ProjectId = run.ProjectId }); return Task.CompletedTask; },
                discard: () => { discarded = true; return Task.CompletedTask; });
        };
        var job = (await Use(s => s.GetRequiredService<JobQueue>().SubmitAsync(owner, project, JobType.Transcribe, "t"))).Job!;
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var blocked = await Delete(grace: TimeSpan.FromMilliseconds(500));

        Assert.That(blocked.State, Is.EqualTo(ProjectLifecycle.CleanupFailed));   // honest: the worker has not stopped
        Assert.That(blocked.Error, Is.EqualTo(CleanupBlocked));
        Assert.That(File.Exists(Original), Is.True);                            // nothing removed under a live run

        release.SetResult();
        for (var i = 0; i < 100 && app.Services.GetRequiredService<ActiveRuns>().ForProject(project).Count > 0; i++)
            await Task.Delay(50);

        Assert.That(discarded, Is.True);
        app.WithDb(db => Expect.None(db.Events, e => e.Kind == EventKind.AnalysisCompleted));
        Assert.That((await Delete()).State, Is.EqualTo(ProjectLifecycle.Deleted));
    }

    // ---- HTTP ---------------------------------------------------------------------------------

    [Test]
    public async Task The_owner_deletes_through_a_confirmed_antiforgery_form()
    {
        var client = await app.SignedInClientAsync(Email, Password);
        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Projects"));
        var token = page.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        var forged = await client.PostAsync($"/Projects/{project}/Delete",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["confirm"] = "true" }));
        var unconfirmed = await client.PostAsync($"/Projects/{project}/Delete",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
        var unknown = await client.PostAsync($"/Projects/{Guid.NewGuid()}/Delete",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["confirm"] = "true" }));
        Assert.That(Row().Lifecycle, Is.EqualTo(ProjectLifecycle.Active));

        var deleted = await client.PostAsync($"/Projects/{project}/Delete",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["confirm"] = "true" }));

        Assert.That(forged.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(unconfirmed.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(RowExists(), Is.False);
    }

    // A confirmation that is not "true" is refused like a missing one, with the same plain message.
    [TestCase("false")]
    [TestCase("yes")]
    [TestCase("")]
    public async Task A_confirmation_that_is_not_true_deletes_nothing(string confirm)
    {
        // Arrange
        var client = await app.SignedInClientAsync(Email, Password);
        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Projects"));
        var token = page.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        // Act
        var response = await client.PostAsync($"/Projects/{project}/Delete",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["confirm"] = confirm }));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("Confirm that you want to delete this project."));
        Assert.That(Row().Lifecycle, Is.EqualTo(ProjectLifecycle.Active));
    }

    // Only the plain field counts: a "form."-prefixed copy can't override an explicit refusal.
    [Test]
    public async Task A_prefixed_confirmation_cannot_override_a_refusal()
    {
        // Arrange
        var client = await app.SignedInClientAsync(Email, Password);
        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Projects"));
        var token = page.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        // Act
        var response = await client.PostAsync($"/Projects/{project}/Delete", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["confirm"] = "false", ["form.Confirm"] = "true",
        }));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(Row().Lifecycle, Is.EqualTo(ProjectLifecycle.Active));
    }
}
