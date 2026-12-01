using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// F-003 suggestions meeting F-004 decisions and F-005 approval: US-004 to US-007, BR-001, TC-003, TC-005.
// A ready 6-second project with one seeded analysis: a quiet span and a flagged repeated-take pair.
public sealed class SuggestionTests : IAsyncLifetime
{
    const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    const string Changed = "This project changed. Review the current version.";
    const string CheckFields = "Check the highlighted fields or time ranges.";
    const string NotYours = "Sign in or open a project you own.";
    const string ReviewFirst = "Keep or review remaining suggestions before approving.";

    static readonly Guid QuietId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    static readonly Guid RepeatId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    // No background worker: requested jobs stay queued, so these tests never race a running job.
    readonly TestApp app = new(services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
    string owner = "";
    Guid project;

    static PlanRange R(long start, long end) => new(start, end);

    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        project = Guid.NewGuid();
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Users.Add(new IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "lesson.mp4", Sha256 = Sha, DurationMs = 6000 });
            db.AnalysisRuns.Add(new AnalysisRun
            {
                ProjectId = project, Number = 1, ThresholdDbfs = -40, MinimumMs = 1500, HandleMs = 300,
                Candidates =
                [
                    new Candidate
                    {
                        Id = QuietId, ProjectId = project, Kind = CandidateKind.Quiet,
                        MeasuredStartMs = 1000, MeasuredEndMs = 4000, ProposedStartMs = 1300, ProposedEndMs = 3700,
                    },
                    new Candidate
                    {
                        Id = RepeatId, ProjectId = project, Kind = CandidateKind.Repeat,
                        EarlierTakeId = Guid.NewGuid(), LaterTakeId = Guid.NewGuid(),
                        EarlierStartMs = 0, EarlierEndMs = 1000, LaterStartMs = 4000, LaterEndMs = 5000,
                        Similarity = 0.9, EarlierText = "we need three steps", LaterText = "we need four steps",
                        Flags = ["Numbers differ: three, four"],
                    },
                ],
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
    Task<T> Sections<T>(Func<SectionService, Task<T>> work) => Use(s => work(s.GetRequiredService<SectionService>()));
    Task<PlanView> Current() => Plans(async p => (await p.CurrentAsync(owner, project))!);

    Task<PlanResult> Decide(int expected, Guid candidate, DecisionChoice choice, bool acknowledge = false) =>
        Plans(p => p.DecideAsync(owner, project, expected, candidate, choice, acknowledge));

    async Task<ApprovalResult> Approve()
    {
        var plan = await Current();
        return await Plans(p => p.ApproveAsync(owner, project, plan.Revision, plan.Digest, true));
    }

    // ---- suggestions are pending, never removals (BR-001) ------------------------------------

    [Fact]
    public async Task Suggestions_arrive_pending_and_nothing_is_removed()
    {
        var plan = await Current();

        Assert.Equal([R(0, 6000)], plan.Kept);
        Assert.Equal(2, plan.Candidates.Count);
        Assert.All(plan.Candidates, c => Assert.Null(c.Decision));
        var quiet = plan.Candidates.Single(c => c.Kind == CandidateKind.Quiet);
        Assert.Equal(R(1300, 3700), quiet.Proposed);
        Assert.Equal(R(1000, 4000), quiet.Measured);
        var repeat = plan.Candidates.Single(c => c.Kind == CandidateKind.Repeat);
        Assert.Equal(["Numbers differ: three, four"], repeat.Flags);
        Assert.Equal("we need four steps", repeat.LaterText);
        Assert.Equal(new DetectorSettings(-40, 1500, 300), plan.Settings);
    }

    [Fact]
    public async Task Approval_is_refused_while_any_suggestion_is_pending()
    {
        await Decide(0, QuietId, DecisionChoice.Keep);

        Assert.Equal(ReviewFirst, (await Approve()).Error);
        app.WithDb(db => Assert.Empty(db.Approvals));
    }

    [Fact]
    public async Task Keeping_all_pending_suggestions_is_one_action_and_then_approval_works()
    {
        var result = await Plans(p => p.KeepPendingAsync(owner, project, 0));

        Assert.Null(result.Error);
        Assert.All(result.Plan!.Candidates, c => Assert.Equal(DecisionChoice.Keep, c.Decision));
        Assert.Equal([R(0, 6000)], result.Plan.Kept);
        Assert.Null((await Approve()).Error);
    }

    // ---- decisions -----------------------------------------------------------------------------

    [Fact]
    public async Task Removing_a_quiet_suggestion_removes_only_its_proposed_interior()
    {
        var result = await Decide(0, QuietId, DecisionChoice.Remove);

        Assert.Null(result.Error);
        Assert.Equal(1, result.Plan!.Revision);
        Assert.Equal([R(1300, 3700)], result.Plan.Removed);
        Assert.Equal([R(0, 1300), R(3700, 6000)], result.Plan.Kept);
    }

    [Fact]
    public async Task A_flagged_removal_needs_its_own_acknowledgement()
    {
        var unacknowledged = await Decide(0, RepeatId, DecisionChoice.RemoveLaterTake);
        var acknowledged = await Decide(0, RepeatId, DecisionChoice.RemoveLaterTake, acknowledge: true);

        Assert.Equal(ReviewFirst, unacknowledged.Error);
        Assert.Null(acknowledged.Error);
        Assert.Equal([R(4000, 5000)], acknowledged.Plan!.Removed);
        Assert.True(acknowledged.Plan.Candidates.Single(c => c.Id == RepeatId).FlagsAcknowledged);
    }

    [Fact]
    public async Task A_repeat_suggestion_can_keep_both_takes_or_remove_the_earlier_one()
    {
        var both = await Decide(0, RepeatId, DecisionChoice.Keep);
        var earlier = await Decide(1, RepeatId, DecisionChoice.RemoveEarlierTake, acknowledge: true);

        Assert.Equal([R(0, 6000)], both.Plan!.Kept);
        Assert.Equal([R(0, 1000)], earlier.Plan!.Removed);
    }

    [Theory]
    [InlineData("quiet", DecisionChoice.RemoveEarlierTake)]
    [InlineData("quiet", DecisionChoice.RemoveLaterTake)]
    [InlineData("repeat", DecisionChoice.Remove)]
    public async Task A_choice_that_does_not_fit_the_suggestion_is_refused(string kind, DecisionChoice choice)
    {
        var result = await Decide(0, kind == "quiet" ? QuietId : RepeatId, choice, acknowledge: true);

        Assert.Equal(CheckFields, result.Error);
        Assert.Equal(0, (await Current()).Revision);
    }

    [Fact]
    public async Task Deciding_from_an_older_revision_is_refused()
    {
        await Decide(0, QuietId, DecisionChoice.Keep);

        Assert.Equal(Changed, (await Decide(0, QuietId, DecisionChoice.Remove)).Error);
    }

    [Fact]
    public async Task Changing_a_removal_back_to_keep_restores_the_range()
    {
        await Decide(0, QuietId, DecisionChoice.Remove);

        var restored = await Decide(1, QuietId, DecisionChoice.Keep);

        Assert.Equal([R(0, 6000)], restored.Plan!.Kept);
        Assert.Equal(2, restored.Plan.Revision);
    }

    [Fact]
    public async Task Manual_and_suggested_removals_are_unioned_not_summed()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 3000, 4500));

        var result = await Decide(1, QuietId, DecisionChoice.Remove);

        Assert.Equal([R(1300, 4500)], result.Plan!.Removed);
        Assert.Equal(2800, result.Plan.OutputMs);   // 6000 - (4500 - 1300)
    }

    [Fact]
    public async Task A_manual_edit_keeps_every_decision_already_made()
    {
        await Decide(0, QuietId, DecisionChoice.Remove);
        await Decide(1, RepeatId, DecisionChoice.Keep);

        var result = await Plans(p => p.RemoveAsync(owner, project, 2, 5500, 6000));

        Assert.Equal([R(1300, 3700), R(5500, 6000)], result.Plan!.Removed);
        Assert.Equal(DecisionChoice.Remove, result.Plan.Candidates.Single(c => c.Id == QuietId).Decision);
        Assert.Equal(DecisionChoice.Keep, result.Plan.Candidates.Single(c => c.Id == RepeatId).Decision);
    }

    [Fact]
    public async Task Restoring_a_manual_range_does_not_undo_a_decided_removal()
    {
        await Decide(0, QuietId, DecisionChoice.Remove);

        var result = await Plans(p => p.RestoreAsync(owner, project, 1, 1000, 4000));

        Assert.Equal([R(1300, 3700)], result.Plan!.Removed);   // the decision still says remove
    }

    [Fact]
    public async Task A_decision_revokes_an_existing_approval()
    {
        await Plans(p => p.KeepPendingAsync(owner, project, 0));
        await Approve();

        await Decide(1, QuietId, DecisionChoice.Remove);

        Assert.Equal(ApprovalState.Revoked, (await Current()).Approval);
    }

    [Fact]
    public async Task The_snapshot_names_the_settings_and_every_decision_in_a_fixed_order()
    {
        await Decide(0, RepeatId, DecisionChoice.RemoveLaterTake, acknowledge: true);
        await Decide(1, QuietId, DecisionChoice.Keep);

        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            "{\"format\":\"roughcut-approval/1\"," +
            "\"source\":{\"sha256\":\"" + Sha + "\",\"durationMs\":6000}," +
            "\"transcript\":{\"state\":\"unavailable\"}," +
            "\"settings\":{\"analysis\":1,\"thresholdDbfs\":-40,\"minimumMs\":1500,\"handleMs\":300}," +
            "\"decisions\":[" +
            "{\"candidate\":\"11111111-1111-1111-1111-111111111111\",\"kind\":\"quiet\",\"choice\":\"keep\",\"removed\":[],\"flagsAcknowledged\":false}," +
            "{\"candidate\":\"22222222-2222-2222-2222-222222222222\",\"kind\":\"repeat\",\"choice\":\"removeLaterTake\",\"removed\":[[4000,5000]],\"flagsAcknowledged\":true}]," +
            "\"plan\":{\"revision\":2,\"removed\":[[4000,5000]],\"kept\":[[0,4000],[5000,6000]]}," +
            "\"acknowledgements\":{\"sourceContextAndJoinsReviewed\":true}}")));

        Assert.Equal(expected, (await Current()).Digest);
    }

    // ---- superseding ---------------------------------------------------------------------------

    [Fact]
    public async Task A_superseded_suggestion_cannot_be_decided_and_its_removal_no_longer_applies()
    {
        await Decide(0, QuietId, DecisionChoice.Remove);
        await Plans(p => p.KeepPendingAsync(owner, project, 1));
        await Approve();

        await Use(async s =>
        {
            var db = s.GetRequiredService<RoughCutDb>();
            await PlanService.SupersedeAsync(db, project, [QuietId]);
            await db.SaveChangesAsync();
            return 0;
        });

        var plan = await Current();
        Assert.Equal([R(0, 6000)], plan.Kept);                 // material is kept again, not silently removed
        Assert.DoesNotContain(plan.Candidates, c => c.Id == QuietId);
        Assert.Equal(ApprovalState.Revoked, plan.Approval);
        Assert.Equal(CheckFields, (await Decide(plan.Revision, QuietId, DecisionChoice.Remove)).Error);
    }

    [Fact]
    public async Task A_transcript_correction_supersedes_repeated_take_suggestions_only()
    {
        app.WithDb(db =>
        {
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "m", Language = "en", Timing = "approximate",
                Lines = [new TranscriptLine { Index = 0, StartMs = 0, EndMs = 1000, Available = true, RawText = "we need three steps", Text = "we need three steps" }],
            });
            db.SaveChanges();
        });

        await Use(s => s.GetRequiredService<TranscriptService>().CorrectAsync(owner, project, 1, 0, "we need 3 steps"));

        var plan = await Current();
        Assert.Equal([QuietId], plan.Candidates.Select(c => c.Id));
    }

    // ---- confirmed sections and takes ---------------------------------------------------------

    [Fact]
    public async Task The_owner_confirms_a_section_of_takes()
    {
        var result = await Sections(s => s.ConfirmAsync(owner, project, [R(0, 2000), R(2500, 4500)]));

        Assert.Null(result.Error);
        var section = Assert.Single(await Sections(s => s.ListAsync(owner, project)));
        Assert.Equal(result.SectionId, section.Id);
        Assert.Equal([R(0, 2000), R(2500, 4500)], section.Takes.Select(t => t.Range));
    }

    [Theory]
    [InlineData(new long[] { 0, 2000 })]                          // one take: nothing to compare
    [InlineData(new long[] { 0, 2000, 1500, 3000 })]              // overlapping takes
    [InlineData(new long[] { 2500, 4500, 0, 2000 })]              // out of source order
    [InlineData(new long[] { 0, 2000, 4000, 6001 })]              // past the end
    [InlineData(new long[] { 0, 2000, 3000, 3000 })]              // empty take
    public async Task Invalid_sections_are_refused(long[] bounds)
    {
        var takes = bounds.Chunk(2).Select(b => R(b[0], b[1])).ToList();

        Assert.Equal(CheckFields, (await Sections(s => s.ConfirmAsync(owner, project, takes))).Error);
        Assert.Empty(await Sections(s => s.ListAsync(owner, project)));
    }

    [Fact]
    public async Task A_take_belongs_to_one_section_only()
    {
        await Sections(s => s.ConfirmAsync(owner, project, [R(0, 2000), R(2500, 4500)]));

        var overlapping = await Sections(s => s.ConfirmAsync(owner, project, [R(4000, 5000), R(5000, 6000)]));

        Assert.Equal(CheckFields, overlapping.Error);
    }

    [Fact]
    public async Task Removing_a_section_supersedes_its_repeated_take_suggestions()
    {
        var sectionId = (await Sections(s => s.ConfirmAsync(owner, project, [R(0, 1000), R(4000, 5000)]))).SectionId!.Value;
        app.WithDb(db =>
        {
            var takes = db.Sections.Include(s => s.Takes).Single().Takes.OrderBy(t => t.Index).ToList();
            var repeat = db.Candidates.Single(c => c.Id == RepeatId);
            (repeat.EarlierTakeId, repeat.LaterTakeId) = (takes[0].Id, takes[1].Id);
            db.SaveChanges();
        });

        Assert.Null(await Sections(s => s.RemoveAsync(owner, project, sectionId)));

        Assert.Equal([QuietId], (await Current()).Candidates.Select(c => c.Id));
        Assert.Empty(await Sections(s => s.ListAsync(owner, project)));
    }

    [Fact]
    public async Task Another_owner_cannot_see_or_change_sections_or_decide()
    {
        Assert.Equal(NotYours, (await Sections(s => s.ConfirmAsync("someone-else", project, [R(0, 1000), R(2000, 3000)]))).Error);
        Assert.Empty(await Sections(s => s.ListAsync("someone-else", project)));
        Assert.Equal(NotYours, (await Plans(p => p.DecideAsync("someone-else", project, 0, QuietId, DecisionChoice.Remove, false))).Error);
        Assert.Equal(NotYours, (await Plans(p => p.KeepPendingAsync("someone-else", project, 0))).Error);
    }

    // ---- proposed take markers (FRD F-003: proposed, then confirmed or adjusted by the owner) -----

    // Lines 0 and 2 open with the same 3 words, so line 2 restarts the take that line 0 began.
    void SeedRestart(bool restartTimed = true) => app.WithDb(db =>
    {
        TranscriptLine Line(int index, long? start, long? end, string text) =>
            new() { Index = index, StartMs = start, EndMs = end, Available = start is not null, RawText = text, Text = text };
        db.TranscriptRevisions.Add(new TranscriptRevision
        {
            ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "m", Language = "en", Timing = "approximate",
            Lines =
            [
                Line(0, 0, 1000, "we need three steps"),
                Line(1, 1000, 2000, "for this loop to work"),
                restartTimed ? Line(2, 2500, 3500, "we need three steps here") : Line(2, null, null, "we need three steps here"),
                Line(3, 3500, 4500, "and that is all"),
            ],
        });
        db.SaveChanges();
    });

    Task<IReadOnlyList<IReadOnlyList<PlanRange>>> Proposals(string? who = null) =>
        Sections(s => s.ProposeAsync(who ?? owner, project));

    [Fact]
    public async Task Take_markers_are_proposed_from_the_transcript_and_can_be_confirmed_as_they_are()
    {
        SeedRestart();

        var proposal = Assert.Single(await Proposals());

        Assert.Equal([R(0, 2500), R(2500, 4500)], proposal);
        Assert.Empty(await Sections(s => s.ListAsync(owner, project)));   // proposing confirms nothing
        Assert.Null((await Sections(s => s.ConfirmAsync(owner, project, proposal))).Error);
    }

    [Fact]
    public async Task Proposals_follow_the_corrected_words()
    {
        SeedRestart();

        await Use(s => s.GetRequiredService<TranscriptService>().CorrectAsync(owner, project, 1, 2, "then we stop here"));

        Assert.Empty(await Proposals());
    }

    [Fact]
    public async Task A_line_without_usable_times_proposes_no_marker()
    {
        SeedRestart(restartTimed: false);

        Assert.Empty(await Proposals());
    }

    [Fact]
    public async Task A_proposal_overlapping_a_confirmed_section_is_left_out()
    {
        SeedRestart();
        await Sections(s => s.ConfirmAsync(owner, project, [R(4000, 5000), R(5000, 6000)]));

        Assert.Empty(await Proposals());
    }

    [Fact]
    public async Task Without_a_transcript_or_for_someone_else_nothing_is_proposed()
    {
        Assert.Empty(await Proposals());

        SeedRestart();
        Assert.Empty(await Proposals("someone-else"));
    }

    // ---- requesting analysis ------------------------------------------------------------------

    [Fact]
    public async Task Analysis_settings_outside_the_limits_are_refused_without_a_job()
    {
        var result = await Use(s => s.GetRequiredService<AnalysisService>()
            .RequestAsync(owner, project, new DetectorSettings(-70, 1500, 300)));

        Assert.Equal(CheckFields, result.Error);
        app.WithDb(db => Assert.Empty(db.Jobs));
    }

    [Fact]
    public async Task Asking_twice_with_the_same_inputs_returns_the_same_analysis_job()
    {
        var first = await Use(s => s.GetRequiredService<AnalysisService>().RequestAsync(owner, project, DetectorSettings.Default));
        var second = await Use(s => s.GetRequiredService<AnalysisService>().RequestAsync(owner, project, DetectorSettings.Default));

        Assert.Equal(JobType.Analyze, first.Job!.Type);
        Assert.Equal(first.Job.Id, second.Job!.Id);
    }
}
