using System.Data.Common;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// Regressions for the 2026-12 audit: deletion racing a correction (BR-006, F-008), a repeated take that one
// choice keeps and another removes (BR-003), a repeated approval stranding its export (F-005, F-006),
// and a cut that ends at the end of the recording (F-004).
public sealed class AuditRegressionTests : IAsyncLifetime
{
    const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    const string Changed = "This project changed. Review the current version.";
    const string TakeConflict = "A take you chose to keep is removed by another choice. Change one of them first.";
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";

    static readonly Guid FirstPair = Guid.Parse("33333333-3333-3333-3333-333333333333");    // takes A and B
    static readonly Guid SecondPair = Guid.Parse("44444444-4444-4444-4444-444444444444");   // takes B and C

    // No background worker: nothing runs while a test arranges its interleaving.
    readonly TestApp app = new(services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
    string owner = "";
    Guid project;

    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync(Email, Password);
        project = Guid.NewGuid();
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "lesson.mp4", Sha256 = Sha, DurationMs = 6000 });
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "model.bin", Language = "en", Timing = "approximate",
                Lines = [new TranscriptLine { Index = 0, StartMs = 0, EndMs = 3000, Available = true, RawText = "Private words.", Text = "Private words." }],
            });
            db.SaveChanges();
        });
    }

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

    Task<T> Plans<T>(Func<PlanService, Task<T>> work) => Use(s => work(s.GetRequiredService<PlanService>()));
    Task<PlanView> Current() => Plans(async p => (await p.CurrentAsync(owner, project))!);

    // Three takes of one passage, A (0-1 s), B (2-3 s), C (4-5 s): A~B and B~C were found similar, pairwise.
    void SeedThreeTakes()
    {
        app.WithDb(db =>
        {
            Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
            db.AnalysisRuns.Add(new AnalysisRun
            {
                ProjectId = project, Number = 1, ThresholdDbfs = -40, MinimumMs = 1500, HandleMs = 300,
                Candidates =
                [
                    new Candidate
                    {
                        Id = FirstPair, ProjectId = project, Kind = CandidateKind.Repeat, EarlierTakeId = a, LaterTakeId = b,
                        EarlierStartMs = 0, EarlierEndMs = 1000, LaterStartMs = 2000, LaterEndMs = 3000,
                        Similarity = 0.9, EarlierText = "take a", LaterText = "take b",
                    },
                    new Candidate
                    {
                        Id = SecondPair, ProjectId = project, Kind = CandidateKind.Repeat, EarlierTakeId = b, LaterTakeId = c,
                        EarlierStartMs = 2000, EarlierEndMs = 3000, LaterStartMs = 4000, LaterEndMs = 5000,
                        Similarity = 0.9, EarlierText = "take b", LaterText = "take c",
                    },
                ],
            });
            db.SaveChanges();
        });
    }

    // ---- Bug 1: a correction paused before its save while deletion completes ------------------

    // Starts the whole deletion right after the correction's first read of `table`, and gives it up to two seconds to
    // finish before the correction goes on. A deletion that must wait for the correction's write lock does not
    // finish in that time: it completes after the correction, as it would in the app.
    sealed class DeleteDuringRead(string table, Func<Task<DeletionResult>> delete) : DbCommandInterceptor
    {
        public Task<DeletionResult>? Deletion { get; private set; }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (Deletion is null && command.CommandText.Contains(table))
            {
                Deletion = Task.Run(delete);
                await Task.WhenAny(Deletion, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken));
            }
            return result;
        }
    }

    async Task<(CorrectionResult Result, DeletionResult Deletion)> CorrectWhileDeletingAsync(string table)
    {
        var interceptor = new DeleteDuringRead(table, () => Use(s => s.GetRequiredService<ProjectDeletion>().DeleteAsync(owner, project)));
        var options = new DbContextOptionsBuilder<RoughCutDb>()
            .UseSqlite($"Data Source={Path.Combine(app.Root, "roughcut.db")}")
            .AddInterceptors(new SqliteBusyTimeout(), interceptor)
            .Options;

        CorrectionResult result;
        await using (var db = new RoughCutDb(options))
        {
            var transcripts = new TranscriptService(db, new JobQueue(db), Options.Create(new LocalToolsOptions()));
            result = await transcripts.CorrectAsync(owner, project, 1, 0, "Corrected private words.");
        }
        return (result, await interceptor.Deletion!);
    }

    // The deletion finishes after the correction's "is the project active" check but before it reads and writes:
    // the correction is refused and writes nothing back.
    [Fact]
    public async Task A_correction_racing_deletion_never_restores_the_transcript()
    {
        var (result, deletion) = await CorrectWhileDeletingAsync("\"Projects\"");

        Assert.Equal(ProjectLifecycle.Deleted, deletion.State);
        Assert.NotNull(result.Error);
        app.WithDb(db =>
        {
            Assert.Equal(ProjectLifecycle.Deleted, db.Projects.Single(p => p.Id == project).Lifecycle);
            Assert.Empty(db.TranscriptRevisions.Where(r => r.ProjectId == project));
        });
    }

    // The deletion arrives while the correction holds the private lines and its write lock: it waits for the
    // correction to finish, then removes every revision, the correction's own included.
    [Fact]
    public async Task A_deletion_arriving_during_a_correction_waits_and_still_removes_every_revision()
    {
        var (_, deletion) = await CorrectWhileDeletingAsync("TranscriptRevisions");

        Assert.Equal(ProjectLifecycle.Deleted, deletion.State);
        app.WithDb(db =>
        {
            Assert.Equal(ProjectLifecycle.Deleted, db.Projects.Single(p => p.Id == project).Lifecycle);
            Assert.Empty(db.TranscriptRevisions.Where(r => r.ProjectId == project));
        });
    }

    // 2026-12 review critique, F8: "Find suggestions" runs on the defaults; the detector settings wait behind one
    // closed Settings disclosure, in plain words, each field showing its default as the placeholder.
    [Fact]
    public async Task Source_tools_keep_detector_settings_in_plain_words_behind_one_disclosure()
    {
        SeedThreeTakes();
        using var client = await app.SignedInClientAsync(Email, Password);
        var page = new AngleSharp.Html.Parser.HtmlParser().ParseDocument(await client.GetStringAsync($"/Projects/{project}/Review"));
        var form = page.QuerySelector("form[action$='/Source/Analyze']")!;
        Assert.Contains(form.Children, c => c.LocalName == "button" && c.TextContent.Trim() == "Find suggestions");
        var settings = form.QuerySelector("details.disclosure")!;
        Assert.False(settings.HasAttribute("open"));
        Assert.Equal("Settings", settings.QuerySelector("summary")!.TextContent.Trim());
        var fields = settings.QuerySelectorAll("label");
        Assert.Equal(["Quiet below (dB)", "Shortest quiet section (ms)", "Padding kept each side (ms)"], fields.Select(f => f.TextContent.Trim()));
        Assert.Equal(["thresholdDbfs", "minimumMs", "handleMs"], fields.Select(f => f.QuerySelector("input")!.GetAttribute("name")));
        var defaults = Analysis.DetectorSettings.Default;
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal([defaults.ThresholdDbfs.ToString(invariant), defaults.MinimumMs.ToString(invariant), defaults.HandleMs.ToString(invariant)],
            fields.Select(f => f.QuerySelector("input")!.GetAttribute("placeholder")));
    }

    // 2026-12 final review, finding 4: a plan saved before decisions and corrections were serialized can hold a
    // removal from a suggestion superseded since: a cut the page does not show. It is never approved, and keeping
    // the remaining suggestions drops it, so the material stays (BR-001).
    [Fact]
    public async Task A_stored_removal_from_a_hidden_suggestion_is_never_approved_and_keeping_drops_it()
    {
        SeedThreeTakes();
        app.WithDb(db =>
        {
            foreach (var candidate in db.Candidates) candidate.Superseded = true;
            db.PlanRevisions.Add(new PlanRevision
            {
                ProjectId = project, Number = 1, BasedOn = 0,
                Decisions = [new PlanDecision { CandidateId = FirstPair, Choice = DecisionChoice.RemoveLaterTake, RemovedStartMs = 2000, RemovedEndMs = 3000 }],
            });
            db.SaveChanges();
        });
        var hidden = await Current();
        using var client = await app.SignedInClientAsync(Email, Password);
        Assert.Contains("Undo outdated cuts", await client.GetStringAsync($"/Projects/{project}/Review"));
        // An approval saved before the fix, of exactly this plan: it approved a cut the page never showed.
        app.WithDb(db =>
        {
            db.Approvals.Add(new Approval { ProjectId = project, PlanRevision = 1, Digest = hidden.Digest, Snapshot = "{}", ApproverId = owner });
            db.SaveChanges();
        });
        Assert.NotEqual(ApprovalState.Approved, (await Current()).Approval);
        Assert.Null(await Plans(p => p.ApprovedSnapshotAsync(project)));   // nothing renders or downloads under it

        var approval = await Plans(p => p.ApproveAsync(owner, project, hidden.Revision, hidden.Digest, reviewed: true));
        Assert.Equal("Keep or review remaining suggestions before approving.", approval.Error);

        var kept = await Plans(p => p.KeepPendingAsync(owner, project, hidden.Revision));
        Assert.Null(kept.Error);
        Assert.Equal(2, kept.Plan!.Revision);
        Assert.Empty(kept.Plan.Removed);
        Assert.DoesNotContain("/Plan/KeepPending", await client.GetStringAsync($"/Projects/{project}/Review"));
        Assert.Null((await Plans(p => p.ApproveAsync(owner, project, kept.Plan.Revision, kept.Plan.Digest, reviewed: true))).Error);
    }

    // ---- Bug 3: one choice keeps a take that another choice removes ----------------------------

    [Fact]
    public async Task A_choice_that_removes_a_take_another_choice_keeps_is_refused()
    {
        SeedThreeTakes();
        var first = await Plans(p => p.DecideAsync(owner, project, 0, FirstPair, DecisionChoice.RemoveLaterTake, false));
        Assert.Null(first.Error);   // B out, A stays

        var second = await Plans(p => p.DecideAsync(owner, project, 1, SecondPair, DecisionChoice.RemoveLaterTake, false));

        Assert.Equal(TakeConflict, second.Error);   // C out "and B stays" would be false: B is already out
        Assert.Equal(1, (await Current()).Revision);
    }

    [Fact]
    public async Task Choices_that_remove_every_take_of_a_passage_are_refused()
    {
        SeedThreeTakes();
        Assert.Null((await Plans(p => p.DecideAsync(owner, project, 0, FirstPair, DecisionChoice.RemoveEarlierTake, false))).Error);

        var second = await Plans(p => p.DecideAsync(owner, project, 1, SecondPair, DecisionChoice.RemoveEarlierTake, false));

        Assert.Equal(TakeConflict, second.Error);   // A out for B, then B out for C would leave the first choice's B gone
    }

    [Fact]
    public async Task A_plan_saved_with_conflicting_choices_cannot_be_approved()
    {
        SeedThreeTakes();
        app.WithDb(db =>
        {
            db.PlanRevisions.Add(new PlanRevision
            {
                ProjectId = project, Number = 1, BasedOn = 0,
                Decisions =
                [
                    new PlanDecision { CandidateId = FirstPair, Choice = DecisionChoice.RemoveLaterTake, RemovedStartMs = 2000, RemovedEndMs = 3000 },
                    new PlanDecision { CandidateId = SecondPair, Choice = DecisionChoice.RemoveLaterTake, RemovedStartMs = 4000, RemovedEndMs = 5000 },
                ],
            });
            db.SaveChanges();
        });
        var plan = await Current();

        var result = await Plans(p => p.ApproveAsync(owner, project, plan.Revision, plan.Digest, true));

        Assert.Equal(TakeConflict, result.Error);
        app.WithDb(db => Assert.Empty(db.Approvals));
    }

    [Fact]
    public async Task A_saved_conflict_can_be_resolved_one_choice_at_a_time()
    {
        SeedThreeTakes();
        app.WithDb(db =>
        {
            db.PlanRevisions.Add(new PlanRevision
            {
                ProjectId = project, Number = 1, BasedOn = 0,
                Decisions =
                [
                    new PlanDecision { CandidateId = FirstPair, Choice = DecisionChoice.RemoveLaterTake, RemovedStartMs = 2000, RemovedEndMs = 3000 },
                    new PlanDecision { CandidateId = SecondPair, Choice = DecisionChoice.RemoveLaterTake, RemovedStartMs = 4000, RemovedEndMs = 5000 },
                ],
            });
            db.SaveChanges();
        });

        var resolved = await Plans(p => p.DecideAsync(owner, project, 1, SecondPair, DecisionChoice.Keep, false));

        Assert.Null(resolved.Error);
        Assert.Null((await Plans(async p => await p.ApproveAsync(owner, project, 2, (await Current()).Digest, true))).Error);
    }

    [Fact]
    public async Task Consistent_choices_across_overlapping_pairs_are_accepted()
    {
        SeedThreeTakes();
        Assert.Null((await Plans(p => p.DecideAsync(owner, project, 0, FirstPair, DecisionChoice.RemoveEarlierTake, false))).Error);
        var second = await Plans(p => p.DecideAsync(owner, project, 1, SecondPair, DecisionChoice.Keep, false));

        Assert.Null(second.Error);   // A out, B and C both stay
        Assert.Null((await Plans(async p => await p.ApproveAsync(owner, project, 2, (await Current()).Digest, true))).Error);
    }

    // ---- Bug 4: approving the same plan twice ---------------------------------------------------

    [Fact]
    public async Task Approving_the_same_plan_again_keeps_its_export_downloadable()
    {
        var plan = await Current();
        var first = await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true));
        Assert.Null(first.Error);

        // The render of the first approval finished and was published.
        var folder = Directory.CreateDirectory(Path.Combine(app.Root, "exports", Guid.NewGuid().ToString("N"))).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, ExportService.VideoName), "video");
        var job = new JobRecord
        {
            ProjectId = project, OwnerId = owner, Type = JobType.Render, RequestKey = ExportService.RequestKey(plan.Digest),
            State = JobState.Succeeded,
        };
        var export = new ExportRecord
        {
            ProjectId = project, JobId = job.Id, ApprovalId = first.ApprovalId!.Value, PlanRevision = 0, Digest = plan.Digest, Folder = folder,
        };
        app.WithDb(db =>
        {
            db.Jobs.Add(job);
            db.Exports.Add(export);
            db.SaveChanges();
        });

        var again = await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true));

        Assert.Null(again.Error);
        Assert.Equal(first.ApprovalId, again.ApprovalId);
        var file = await Use(s => s.GetRequiredService<ExportService>().FileAsync(owner, export.Id, ExportFileKind.Video));
        Assert.Null(file.Error);
        var render = await Use(s => s.GetRequiredService<ExportService>().RequestAsync(owner, project, again.ApprovalId!.Value));
        Assert.Equal(job.Id, render.Job?.Id);
        app.WithDb(db => Assert.Single(db.Approvals));
    }

    // ---- Bug 5: a cut that ends where the recording ends ----------------------------------------

    [Fact]
    public async Task The_plan_page_shows_a_cut_of_the_last_half_second()
    {
        Assert.Null((await Plans(p => p.RemoveAsync(owner, project, 0, 5970, 6000))).Error);   // marker starts at 99.5 %
        var client = await app.SignedInClientAsync(Email, Password);

        var response = await client.GetAsync($"/Projects/{project}/Plan");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
