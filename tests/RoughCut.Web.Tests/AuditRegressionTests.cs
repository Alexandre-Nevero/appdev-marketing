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
public sealed class AuditRegressionTests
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

    [SetUp]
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
        var options = TestDb.OptionsFor(SqlServerStorage.ConnectionStringFor(app.Root), interceptor);

        CorrectionResult result;
        await using (var db = new ApplicationDbContext(options))
        {
            var transcripts = new TranscriptService(db, new JobQueue(db), Options.Create(new LocalToolsOptions()));
            result = await transcripts.CorrectAsync(owner, project, 1, 0, "Corrected private words.");
        }
        return (result, await interceptor.Deletion!);
    }

    // The deletion finishes after the correction's "is the project active" check but before it reads and writes:
    // the correction is refused and writes nothing back.
    [Test]
    public async Task A_correction_racing_deletion_never_restores_the_transcript()
    {
        // Act
        var (result, deletion) = await CorrectWhileDeletingAsync("[Projects]");

        // Assert
        Assert.That(deletion.State, Is.EqualTo(ProjectLifecycle.Deleted));
        Assert.That(result.Error, Is.Not.Null);
        app.WithDb(db =>
        {
            Assert.That(db.Projects.Any(p => p.Id == project), Is.False);   // the row itself is gone
            Assert.That(db.TranscriptRevisions.Where(r => r.ProjectId == project), Is.Empty);
        });
    }

    // The deletion arrives while the correction holds the private lines and its write lock: it waits for the
    // correction to finish, then removes every revision, the correction's own included.
    [Test]
    public async Task A_deletion_arriving_during_a_correction_waits_and_still_removes_every_revision()
    {
        // Act
        var (_, deletion) = await CorrectWhileDeletingAsync("TranscriptRevisions");

        // Assert
        Assert.That(deletion.State, Is.EqualTo(ProjectLifecycle.Deleted));
        app.WithDb(db =>
        {
            Assert.That(db.Projects.Any(p => p.Id == project), Is.False);   // the row itself is gone
            Assert.That(db.TranscriptRevisions.Where(r => r.ProjectId == project), Is.Empty);
        });
    }

    // 2026-12 review critique, F8: "Find suggestions" runs on the defaults; the detector settings wait behind one
    // closed Settings disclosure, in plain words, each field showing its default as the placeholder.
    [Test]
    public async Task Source_tools_keep_detector_settings_in_plain_words_behind_one_disclosure()
    {
        SeedThreeTakes();
        using var client = await app.SignedInClientAsync(Email, Password);
        var page = new AngleSharp.Html.Parser.HtmlParser().ParseDocument(await client.GetStringAsync($"/Projects/{project}/Review"));
        // Finding suggestions again runs on the defaults unless a field is filled; the settings sit in one closed menu.
        var settings = page.QuerySelector("details#source-tools")!;
        Assert.That(settings.HasAttribute("open"), Is.False);
        Assert.That(settings.QuerySelector("summary")!.GetAttribute("aria-label"), Is.EqualTo("Detection settings"));
        var form = settings.QuerySelector("form[action$='/Source/Analyze']")!;
        Assert.That(form.QuerySelector("button")!.TextContent.Trim(), Is.EqualTo("Find suggestions again"));
        var fields = form.QuerySelectorAll("label");
        Expect.Each(fields, f => Assert.That(f.QuerySelector("input")!.GetAttribute("value"), Is.Null));   // empty: the defaults
        Assert.That(fields.Select(f => f.TextContent.Trim()), Is.EqualTo(["Quiet below (dB)", "Shortest pause (ms)", "Padding kept each side (ms)"]));
        Assert.That(fields.Select(f => f.QuerySelector("input")!.GetAttribute("name")), Is.EqualTo(["thresholdDbfs", "minimumMs", "handleMs"]));
        var defaults = Analysis.DetectorSettings.Default;
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        Assert.That(fields.Select(f => f.QuerySelector("input")!.GetAttribute("placeholder")), Is.EqualTo([defaults.ThresholdDbfs.ToString(invariant), defaults.MinimumMs.ToString(invariant), defaults.HandleMs.ToString(invariant)]));
    }

    // 2026-12 final review, finding 4: a plan saved before decisions and corrections were serialized can hold a
    // removal from a suggestion superseded since: a cut the page does not show. It is never approved, and keeping
    // the remaining suggestions drops it, so the material stays (BR-001).
    [Test]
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
        Assert.That(await client.GetStringAsync($"/Projects/{project}/Review"), Does.Contain("Undo outdated cuts"));
        // An approval saved before the fix, of exactly this plan: it approved a cut the page never showed.
        app.WithDb(db =>
        {
            db.Approvals.Add(new Approval { ProjectId = project, PlanRevision = 1, Digest = hidden.Digest, Snapshot = "{}", ApproverId = owner });
            db.SaveChanges();
        });
        Assert.That((await Current()).Approval, Is.Not.EqualTo(ApprovalState.Approved));
        Assert.That(await Plans(p => p.ApprovedSnapshotAsync(project)), Is.Null);   // nothing renders or downloads under it

        var approval = await Plans(p => p.ApproveAsync(owner, project, hidden.Revision, hidden.Digest, reviewed: true));
        Assert.That(approval.Error, Is.EqualTo("Keep or review remaining suggestions before approving."));

        var kept = await Plans(p => p.KeepPendingAsync(owner, project, hidden.Revision));
        Assert.That(kept.Error, Is.Null);
        Assert.That(kept.Plan!.Revision, Is.EqualTo(2));
        Assert.That(kept.Plan.Removed, Is.Empty);
        Assert.That(await client.GetStringAsync($"/Projects/{project}/Review"), Does.Not.Contain("/Plan/KeepPending"));
        Assert.That((await Plans(p => p.ApproveAsync(owner, project, kept.Plan.Revision, kept.Plan.Digest, reviewed: true))).Error, Is.Null);
    }

    // ---- Bug 3: one choice keeps a take that another choice removes ----------------------------

    [Test]
    public async Task A_choice_that_removes_a_take_another_choice_keeps_is_refused()
    {
        SeedThreeTakes();
        var first = await Plans(p => p.DecideAsync(owner, project, 0, FirstPair, DecisionChoice.RemoveLaterTake, false));
        Assert.That(first.Error, Is.Null);   // B out, A stays

        var second = await Plans(p => p.DecideAsync(owner, project, 1, SecondPair, DecisionChoice.RemoveLaterTake, false));

        Assert.That(second.Error, Is.EqualTo(TakeConflict));   // C out "and B stays" would be false: B is already out
        Assert.That((await Current()).Revision, Is.EqualTo(1));
    }

    [Test]
    public async Task Choices_that_remove_every_take_of_a_passage_are_refused()
    {
        SeedThreeTakes();
        Assert.That((await Plans(p => p.DecideAsync(owner, project, 0, FirstPair, DecisionChoice.RemoveEarlierTake, false))).Error, Is.Null);

        var second = await Plans(p => p.DecideAsync(owner, project, 1, SecondPair, DecisionChoice.RemoveEarlierTake, false));

        Assert.That(second.Error, Is.EqualTo(TakeConflict));   // A out for B, then B out for C would leave the first choice's B gone
    }

    [Test]
    public async Task A_plan_saved_with_conflicting_choices_cannot_be_approved()
    {
        // Arrange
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

        // Act
        var result = await Plans(p => p.ApproveAsync(owner, project, plan.Revision, plan.Digest, true));

        // Assert
        Assert.That(result.Error, Is.EqualTo(TakeConflict));
        app.WithDb(db => Assert.That(db.Approvals, Is.Empty));
    }

    [Test]
    public async Task A_saved_conflict_can_be_resolved_one_choice_at_a_time()
    {
        // Arrange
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

        // Act
        var resolved = await Plans(p => p.DecideAsync(owner, project, 1, SecondPair, DecisionChoice.Keep, false));

        // Assert
        Assert.That(resolved.Error, Is.Null);
        Assert.That((await Plans(async p => await p.ApproveAsync(owner, project, 2, (await Current()).Digest, true))).Error, Is.Null);
    }

    [Test]
    public async Task Consistent_choices_across_overlapping_pairs_are_accepted()
    {
        SeedThreeTakes();
        Assert.That((await Plans(p => p.DecideAsync(owner, project, 0, FirstPair, DecisionChoice.RemoveEarlierTake, false))).Error, Is.Null);
        var second = await Plans(p => p.DecideAsync(owner, project, 1, SecondPair, DecisionChoice.Keep, false));

        Assert.That(second.Error, Is.Null);   // A out, B and C both stay
        Assert.That((await Plans(async p => await p.ApproveAsync(owner, project, 2, (await Current()).Digest, true))).Error, Is.Null);
    }

    // ---- Bug 4: approving the same plan twice ---------------------------------------------------

    [Test]
    public async Task Approving_the_same_plan_again_keeps_its_export_downloadable()
    {
        var plan = await Current();
        var first = await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true));
        Assert.That(first.Error, Is.Null);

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

        Assert.That(again.Error, Is.Null);
        Assert.That(again.ApprovalId, Is.EqualTo(first.ApprovalId));
        var file = await Use(s => s.GetRequiredService<ExportService>().FileAsync(owner, export.Id, ExportFileKind.Video));
        Assert.That(file.Error, Is.Null);
        var render = await Use(s => s.GetRequiredService<ExportService>().RequestAsync(owner, project, again.ApprovalId!.Value));
        Assert.That(render.Job?.Id, Is.EqualTo(job.Id));
        app.WithDb(db => Expect.Single(db.Approvals));
    }

    // ---- Bug 5: a cut that ends where the recording ends ----------------------------------------

    [Test]
    public async Task The_plan_page_shows_a_cut_of_the_last_half_second()
    {
        Assert.That((await Plans(p => p.RemoveAsync(owner, project, 0, 5970, 6000))).Error, Is.Null);   // marker starts at 99.5 %
        var client = await app.SignedInClientAsync(Email, Password);

        var response = await client.GetAsync($"/Projects/{project}/Export");   // the final cut page draws the plan

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }
}
