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
public sealed class SuggestionTests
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

    [SetUp]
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

    [Test]
    public async Task Suggestions_arrive_pending_and_nothing_is_removed()
    {
        // Act
        var plan = await Current();

        // Assert
        Assert.That(plan.Kept, Is.EqualTo([R(0, 6000)]));
        Assert.That(plan.Candidates.Count, Is.EqualTo(2));
        Expect.Each(plan.Candidates, c => Assert.That(c.Decision, Is.Null));
        var quiet = plan.Candidates.Single(c => c.Kind == CandidateKind.Quiet);
        Assert.That(quiet.Proposed, Is.EqualTo(R(1300, 3700)));
        Assert.That(quiet.Measured, Is.EqualTo(R(1000, 4000)));
        var repeat = plan.Candidates.Single(c => c.Kind == CandidateKind.Repeat);
        Assert.That(repeat.Flags, Is.EqualTo(["Numbers differ: three, four"]));
        Assert.That(repeat.LaterText, Is.EqualTo("we need four steps"));
        Assert.That(plan.Settings, Is.EqualTo(new DetectorSettings(-40, 1500, 300)));
    }

    [Test]
    public async Task Approval_is_refused_while_any_suggestion_is_pending()
    {
        // Act
        await Decide(0, QuietId, DecisionChoice.Keep);

        // Assert
        Assert.That((await Approve()).Error, Is.EqualTo(ReviewFirst));
        app.WithDb(db => Assert.That(db.Approvals, Is.Empty));
    }

    [Test]
    public async Task Keeping_all_pending_suggestions_is_one_action_and_then_approval_works()
    {
        // Act
        var result = await Plans(p => p.KeepPendingAsync(owner, project, 0));

        // Assert
        Assert.That(result.Error, Is.Null);
        Expect.Each(result.Plan!.Candidates, c => Assert.That(c.Decision, Is.EqualTo(DecisionChoice.Keep)));
        Assert.That(result.Plan.Kept, Is.EqualTo([R(0, 6000)]));
        Assert.That((await Approve()).Error, Is.Null);
    }

    // ---- decisions -----------------------------------------------------------------------------

    // "Review later" parks a suggestion: nothing is removed, and it still blocks approval until decided or kept.
    [Test]
    public async Task Review_later_removes_nothing_and_still_counts_as_open()
    {
        // Act
        var result = await Decide(0, QuietId, DecisionChoice.Later);

        // Assert
        Assert.That(result.Error, Is.Null);
        Assert.That(result.Plan!.Candidates.Single(c => c.Id == QuietId).Decision, Is.EqualTo(DecisionChoice.Later));
        Assert.That(result.Plan.Removed, Is.Empty);
        await Decide(1, RepeatId, DecisionChoice.Keep);
        Assert.That((await Approve()).Error, Is.EqualTo(ReviewFirst));
    }

    [Test]
    public async Task Keep_remaining_also_keeps_the_ones_left_for_later()
    {
        // Arrange
        await Decide(0, QuietId, DecisionChoice.Later);

        // Act
        var result = await Plans(p => p.KeepPendingAsync(owner, project, 1));

        // Assert
        Expect.Each(result.Plan!.Candidates, c => Assert.That(c.Decision, Is.EqualTo(DecisionChoice.Keep)));
        Assert.That((await Approve()).Error, Is.Null);
    }


    [Test]
    public async Task Removing_a_quiet_suggestion_removes_only_its_proposed_interior()
    {
        // Act
        var result = await Decide(0, QuietId, DecisionChoice.Remove);

        // Assert
        Assert.That(result.Error, Is.Null);
        Assert.That(result.Plan!.Revision, Is.EqualTo(1));
        Assert.That(result.Plan.Removed, Is.EqualTo([R(1300, 3700)]));
        Assert.That(result.Plan.Kept, Is.EqualTo([R(0, 1300), R(3700, 6000)]));
    }

    [Test]
    public async Task A_flagged_removal_needs_its_own_acknowledgement()
    {
        var unacknowledged = await Decide(0, RepeatId, DecisionChoice.RemoveLaterTake);
        var acknowledged = await Decide(0, RepeatId, DecisionChoice.RemoveLaterTake, acknowledge: true);

        Assert.That(unacknowledged.Error, Is.EqualTo(ReviewFirst));
        Assert.That(acknowledged.Error, Is.Null);
        Assert.That(acknowledged.Plan!.Removed, Is.EqualTo([R(4000, 5000)]));
        Assert.That(acknowledged.Plan.Candidates.Single(c => c.Id == RepeatId).FlagsAcknowledged, Is.True);
    }

    [Test]
    public async Task A_repeat_suggestion_can_keep_both_takes_or_remove_the_earlier_one()
    {
        var both = await Decide(0, RepeatId, DecisionChoice.Keep);
        var earlier = await Decide(1, RepeatId, DecisionChoice.RemoveEarlierTake, acknowledge: true);

        Assert.That(both.Plan!.Kept, Is.EqualTo([R(0, 6000)]));
        Assert.That(earlier.Plan!.Removed, Is.EqualTo([R(0, 1000)]));
    }

    [TestCase("quiet", DecisionChoice.RemoveEarlierTake)]
    [TestCase("quiet", DecisionChoice.RemoveLaterTake)]
    [TestCase("repeat", DecisionChoice.Remove)]
    public async Task A_choice_that_does_not_fit_the_suggestion_is_refused(string kind, DecisionChoice choice)
    {
        // Act
        var result = await Decide(0, kind == "quiet" ? QuietId : RepeatId, choice, acknowledge: true);

        // Assert
        Assert.That(result.Error, Is.EqualTo(CheckFields));
        Assert.That((await Current()).Revision, Is.EqualTo(0));
    }

    [Test]
    public async Task Deciding_from_an_older_revision_is_refused()
    {
        // Act
        await Decide(0, QuietId, DecisionChoice.Keep);

        // Assert
        Assert.That((await Decide(0, QuietId, DecisionChoice.Remove)).Error, Is.EqualTo(Changed));
    }

    [Test]
    public async Task Changing_a_removal_back_to_keep_restores_the_range()
    {
        // Arrange
        await Decide(0, QuietId, DecisionChoice.Remove);

        // Act
        var restored = await Decide(1, QuietId, DecisionChoice.Keep);

        // Assert
        Assert.That(restored.Plan!.Kept, Is.EqualTo([R(0, 6000)]));
        Assert.That(restored.Plan.Revision, Is.EqualTo(2));
    }

    [Test]
    public async Task Manual_and_suggested_removals_are_unioned_not_summed()
    {
        // Arrange
        await Plans(p => p.RemoveAsync(owner, project, 0, 3000, 4500));

        // Act
        var result = await Decide(1, QuietId, DecisionChoice.Remove);

        // Assert
        Assert.That(result.Plan!.Removed, Is.EqualTo([R(1300, 4500)]));
        Assert.That(result.Plan.OutputMs, Is.EqualTo(2800));   // 6000 - (4500 - 1300)
    }

    [Test]
    public async Task A_manual_edit_keeps_every_decision_already_made()
    {
        // Arrange
        await Decide(0, QuietId, DecisionChoice.Remove);
        await Decide(1, RepeatId, DecisionChoice.Keep);

        // Act
        var result = await Plans(p => p.RemoveAsync(owner, project, 2, 5500, 6000));

        // Assert
        Assert.That(result.Plan!.Removed, Is.EqualTo([R(1300, 3700), R(5500, 6000)]));
        Assert.That(result.Plan.Candidates.Single(c => c.Id == QuietId).Decision, Is.EqualTo(DecisionChoice.Remove));
        Assert.That(result.Plan.Candidates.Single(c => c.Id == RepeatId).Decision, Is.EqualTo(DecisionChoice.Keep));
    }

    [Test]
    public async Task Restoring_a_manual_range_does_not_undo_a_decided_removal()
    {
        // Arrange
        await Decide(0, QuietId, DecisionChoice.Remove);

        // Act
        var result = await Plans(p => p.RestoreAsync(owner, project, 1, 1000, 4000));

        // Assert
        Assert.That(result.Plan!.Removed, Is.EqualTo([R(1300, 3700)]));   // the decision still says remove
    }

    [Test]
    public async Task A_decision_revokes_an_existing_approval()
    {
        // Arrange
        await Plans(p => p.KeepPendingAsync(owner, project, 0));
        await Approve();

        // Act
        await Decide(1, QuietId, DecisionChoice.Remove);

        // Assert
        Assert.That((await Current()).Approval, Is.EqualTo(ApprovalState.Revoked));
    }

    [Test]
    public async Task The_snapshot_names_the_settings_and_every_decision_in_a_fixed_order()
    {
        // Arrange
        await Decide(0, RepeatId, DecisionChoice.RemoveLaterTake, acknowledge: true);
        await Decide(1, QuietId, DecisionChoice.Keep);

        // Act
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

        // Assert
        Assert.That((await Current()).Digest, Is.EqualTo(expected));
    }

    // ---- superseding ---------------------------------------------------------------------------

    [Test]
    public async Task A_superseded_suggestion_cannot_be_decided_and_its_removal_no_longer_applies()
    {
        await Decide(0, QuietId, DecisionChoice.Remove);
        await Plans(p => p.KeepPendingAsync(owner, project, 1));
        await Approve();

        await Use(async s =>
        {
            var db = s.GetRequiredService<ApplicationDbContext>();
            await PlanService.SupersedeAsync(db, project, [QuietId]);
            await db.SaveChangesAsync();
            return 0;
        });

        var plan = await Current();
        Assert.That(plan.Kept, Is.EqualTo([R(0, 6000)]));                 // material is kept again, not silently removed
        Expect.None(plan.Candidates, c => c.Id == QuietId);
        Assert.That(plan.Approval, Is.EqualTo(ApprovalState.Revoked));
        Assert.That((await Decide(plan.Revision, QuietId, DecisionChoice.Remove)).Error, Is.EqualTo(CheckFields));
    }

    [Test]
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
        Assert.That(plan.Candidates.Select(c => c.Id), Is.EqualTo([QuietId]));
    }

    // ---- confirmed sections and takes ---------------------------------------------------------

    [Test]
    public async Task The_owner_confirms_a_section_of_takes()
    {
        // Act
        var result = await Sections(s => s.ConfirmAsync(owner, project, [R(0, 2000), R(2500, 4500)]));

        // Assert
        Assert.That(result.Error, Is.Null);
        var section = Expect.Single(await Sections(s => s.ListAsync(owner, project)));
        Assert.That(section.Id, Is.EqualTo(result.SectionId));
        Assert.That(section.Takes.Select(t => t.Range), Is.EqualTo([R(0, 2000), R(2500, 4500)]));
    }

    [TestCase(new long[] { 0, 2000 })]                          // one take: nothing to compare
    [TestCase(new long[] { 0, 2000, 1500, 3000 })]              // overlapping takes
    [TestCase(new long[] { 2500, 4500, 0, 2000 })]              // out of source order
    [TestCase(new long[] { 0, 2000, 4000, 6001 })]              // past the end
    [TestCase(new long[] { 0, 2000, 3000, 3000 })]              // empty take
    public async Task Invalid_sections_are_refused(long[] bounds)
    {
        // Arrange
        var takes = bounds.Chunk(2).Select(b => R(b[0], b[1])).ToList();

        // Act and assert
        Assert.That((await Sections(s => s.ConfirmAsync(owner, project, takes))).Error, Is.EqualTo(CheckFields));
        Assert.That(await Sections(s => s.ListAsync(owner, project)), Is.Empty);
    }

    [Test]
    public async Task A_take_belongs_to_one_section_only()
    {
        // Arrange
        await Sections(s => s.ConfirmAsync(owner, project, [R(0, 2000), R(2500, 4500)]));

        // Act
        var overlapping = await Sections(s => s.ConfirmAsync(owner, project, [R(4000, 5000), R(5000, 6000)]));

        // Assert
        Assert.That(overlapping.Error, Is.EqualTo(CheckFields));
    }

    [Test]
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

        Assert.That(await Sections(s => s.RemoveAsync(owner, project, sectionId)), Is.Null);

        Assert.That((await Current()).Candidates.Select(c => c.Id), Is.EqualTo([QuietId]));
        Assert.That(await Sections(s => s.ListAsync(owner, project)), Is.Empty);
    }

    [Test]
    public async Task Another_owner_cannot_see_or_change_sections_or_decide()
    {
        Assert.That((await Sections(s => s.ConfirmAsync("someone-else", project, [R(0, 1000), R(2000, 3000)]))).Error, Is.EqualTo(NotYours));
        Assert.That(await Sections(s => s.ListAsync("someone-else", project)), Is.Empty);
        Assert.That((await Plans(p => p.DecideAsync("someone-else", project, 0, QuietId, DecisionChoice.Remove, false))).Error, Is.EqualTo(NotYours));
        Assert.That((await Plans(p => p.KeepPendingAsync("someone-else", project, 0))).Error, Is.EqualTo(NotYours));
    }

    // ---- requesting analysis ------------------------------------------------------------------

    [Test]
    public async Task Analysis_settings_outside_the_limits_are_refused_without_a_job()
    {
        // Act
        var result = await Use(s => s.GetRequiredService<AnalysisService>()
            .RequestAsync(owner, project, new DetectorSettings(-70, 1500, 300)));

        // Assert
        Assert.That(result.Error, Is.EqualTo(CheckFields));
        app.WithDb(db => Assert.That(db.Jobs, Is.Empty));
    }

    [Test]
    public async Task Asking_twice_with_the_same_inputs_returns_the_same_analysis_job()
    {
        var first = await Use(s => s.GetRequiredService<AnalysisService>().RequestAsync(owner, project, DetectorSettings.Default));
        var second = await Use(s => s.GetRequiredService<AnalysisService>().RequestAsync(owner, project, DetectorSettings.Default));

        Assert.That(first.Job!.Type, Is.EqualTo(JobType.Analyze));
        Assert.That(second.Job!.Id, Is.EqualTo(first.Job.Id));
    }
}
