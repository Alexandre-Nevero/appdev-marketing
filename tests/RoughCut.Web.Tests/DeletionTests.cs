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
public sealed class DeletionTests : IAsyncLifetime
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

    public async Task InitializeAsync()
    {
        app = new TestApp(services => services.AddSingleton<IJobHandler>(handler));
        await app.CreateOwnerAsync(Email, Password);
        app.WithDb(db => owner = db.Users.Single().Id);
        root = app.Services.GetRequiredService<PrivateStorage>().Root;
        project = Seed();
    }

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

    Project Tombstone()
    {
        Project p = null!;
        app.WithDb(db => p = db.Projects.AsNoTracking().Single(x => x.Id == project));
        return p;
    }

    void AssertNoPrivateRowsLeft() => app.WithDb(db =>
    {
        Assert.Empty(db.Sources.Where(s => s.ProjectId == project));
        Assert.Empty(db.TranscriptRevisions.Where(r => r.ProjectId == project));
        Assert.Empty(db.Set<TranscriptLine>());
        Assert.Empty(db.PlanRevisions.Where(r => r.ProjectId == project));
        Assert.Empty(db.Approvals.Where(a => a.ProjectId == project));
        Assert.Empty(db.Exports.Where(e => e.ProjectId == project));
        Assert.Empty(db.Jobs.Where(j => j.ProjectId == project));
        Assert.Empty(db.Sections.Where(s => s.ProjectId == project));
        Assert.Empty(db.Candidates.Where(c => c.ProjectId == project));
        Assert.Empty(db.AnalysisRuns.Where(r => r.ProjectId == project));
    });

    // ---- full cleanup -------------------------------------------------------------------------

    [Fact]
    public async Task Deleting_removes_every_managed_file_and_private_row_and_keeps_only_a_tombstone()
    {
        var result = await Delete();

        Assert.Equal(ProjectLifecycle.Deleted, result.State);
        Assert.Null(result.Error);
        Assert.False(File.Exists(Original));
        Assert.False(Directory.Exists(Path.GetDirectoryName(Original)));   // its private folder goes too
        Assert.False(Directory.Exists(ExportFolder));
        Assert.False(Directory.Exists(WorkFolder));
        Assert.False(Directory.Exists(StagingFolder));
        AssertNoPrivateRowsLeft();
        var tombstone = Tombstone();
        Assert.Equal(ProjectLifecycle.Deleted, tombstone.Lifecycle);
        Assert.DoesNotContain("Private", tombstone.Title);   // the title is private payload too
        Assert.NotNull(tombstone.DeletedAtUtc);
        app.WithDb(db => Assert.Contains(db.Events, e => e.Kind == EventKind.CleanupCompleted && e.ProjectId == project));
    }

    [Fact]
    public async Task A_deleted_project_is_no_longer_listed()
    {
        await Delete();

        var projects = await Use(s => s.GetRequiredService<ProjectList>().ForOwnerAsync(owner));

        Assert.Empty(projects);
    }

    [Fact]
    public async Task Deleting_again_is_harmless_and_reports_deleted()
    {
        await Delete();

        var again = await Delete();

        Assert.Equal(ProjectLifecycle.Deleted, again.State);
        Assert.Null(again.Error);
    }

    [Fact]
    public async Task Another_owner_cannot_delete_or_learn_anything()
    {
        app.WithDb(db =>
        {
            db.Users.Add(new IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            db.SaveChanges();
        });

        var result = await Delete(who: "someone-else");

        Assert.Equal(NotYours, result.Error);
        Assert.Null(result.State);
        Assert.Equal(ProjectLifecycle.Active, Tombstone().Lifecycle);
        Assert.True(File.Exists(Original));
    }

    // ---- honest, retryable failure -------------------------------------------------------------

    [Fact]
    public async Task A_file_that_cannot_be_removed_leaves_access_blocked_and_cleanup_retryable()
    {
        Guid? exportId = null;
        app.WithDb(db => exportId = db.Exports.Single().Id);
        DeletionResult failed;
        using (File.Open(Original, FileMode.Open, FileAccess.Read, FileShare.None))   // something else holds the file
        {
            failed = await Delete();

            // Access is blocked at once, even though cleanup is not finished.
            Assert.Null(await Use(s => s.GetRequiredService<PlanService>().CurrentAsync(owner, project)));
            Assert.Equal(NotYours, (await Use(s => s.GetRequiredService<ExportService>().FileAsync(owner, exportId!.Value, ExportFileKind.Video))).Error);
            Assert.NotNull((await Use(s => s.GetRequiredService<JobQueue>().SubmitAsync(owner, project, JobType.Transcribe, "again"))).Error);
            Assert.Empty(await Use(s => s.GetRequiredService<ProjectList>().ForOwnerAsync(owner)));
            Assert.Null(await Use(s => s.GetRequiredService<Transcription.TranscriptService>().CurrentAsync(owner, project)));
            Assert.Empty(await Use(s => s.GetRequiredService<Analysis.SectionService>().ListAsync(owner, project)));
            Assert.Equal(NotYours, (await Use(s => s.GetRequiredService<Analysis.AnalysisService>()
                .RequestAsync(owner, project, Analysis.DetectorSettings.Default))).Error);
            var client = await app.SignedInClientAsync(Email, Password);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Projects/{project}/source")).StatusCode);
        }

        Assert.Equal(ProjectLifecycle.CleanupFailed, failed.State);
        Assert.Equal(CleanupBlocked, failed.Error);
        Assert.Equal(ProjectLifecycle.CleanupFailed, Tombstone().Lifecycle);   // never reported as deleted
        app.WithDb(db => Assert.Contains(db.Events, e => e.Kind == EventKind.CleanupFailed && e.ProjectId == project));
        Assert.Contains(await Use(s => s.GetRequiredService<ProjectDeletion>().UnfinishedAsync(owner)),
            d => d.ProjectId == project && d.State == ProjectLifecycle.CleanupFailed);

        var retried = await Delete();

        Assert.Equal(ProjectLifecycle.Deleted, retried.State);
        Assert.False(File.Exists(Original));
        AssertNoPrivateRowsLeft();
        Assert.Empty(await Use(s => s.GetRequiredService<ProjectDeletion>().UnfinishedAsync(owner)));
    }

    // ---- live jobs ----------------------------------------------------------------------------

    [Fact]
    public async Task A_queued_job_is_cancelled()
    {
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

        var result = await Use(async s =>
        {
            var deletion = s.GetRequiredService<ProjectDeletion>();
            deletion.Observe = () => app.WithDb(db => seen = db.Jobs.AsNoTracking().Single(j => j.Id == queued.Id).State);
            return await deletion.DeleteAsync(owner, project);
        });

        Assert.Equal(JobState.Cancelled, seen);   // cancelled before any file was touched
        Assert.Equal(ProjectLifecycle.Deleted, result.State);
    }

    [Fact]
    public async Task A_running_job_is_stopped_before_files_are_removed()
    {
        handler.Behaviour = async (run, cancellation) =>
        {
            await Task.Delay(Timeout.Infinite, cancellation);   // a tool that stops when cancelled
            return JobOutcome.Success();
        };
        var job = (await Use(s => s.GetRequiredService<JobQueue>().SubmitAsync(owner, project, JobType.Transcribe, "t"))).Job!;
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var result = await Delete();

        Assert.Equal(ProjectLifecycle.Deleted, result.State);
        Assert.Empty(app.Services.GetRequiredService<ActiveRuns>().ForProject(project));
    }

    [Fact]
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

        Assert.Equal(ProjectLifecycle.CleanupFailed, blocked.State);   // honest: the worker has not stopped
        Assert.Equal(CleanupBlocked, blocked.Error);
        Assert.True(File.Exists(Original));                            // nothing removed under a live run

        release.SetResult();
        for (var i = 0; i < 100 && app.Services.GetRequiredService<ActiveRuns>().ForProject(project).Count > 0; i++)
            await Task.Delay(50);

        Assert.True(discarded);
        app.WithDb(db => Assert.DoesNotContain(db.Events, e => e.Kind == EventKind.AnalysisCompleted));
        Assert.Equal(ProjectLifecycle.Deleted, (await Delete()).State);
    }

    // ---- HTTP ---------------------------------------------------------------------------------

    [Fact]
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
        Assert.Equal(ProjectLifecycle.Active, Tombstone().Lifecycle);

        var deleted = await client.PostAsync($"/Projects/{project}/Delete",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["confirm"] = "true" }));

        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unconfirmed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        Assert.Equal(ProjectLifecycle.Deleted, Tombstone().Lifecycle);
    }
}
