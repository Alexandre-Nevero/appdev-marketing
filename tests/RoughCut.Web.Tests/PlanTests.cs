using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// F-004 plan editing and F-005 exact-revision approval: US-005, US-006, US-007, TC-004, TC-005.
// The project is seeded directly: a ready 6-second source, like the FRD §6.1 fixture.
public sealed class PlanTests
{
    const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    const string Changed = "This project changed. Review the current version.";
    const string CheckFields = "Check the highlighted fields or time ranges.";
    const string NotYours = "Sign in or open a project you own.";
    const string ReviewFirst = "Keep or review remaining suggestions before approving.";

    readonly TestApp app = new();
    string owner = "";
    string stranger = "";
    Guid project;

    static PlanRange R(long start, long end) => new(start, end);

    [SetUp]
    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            // This app has exactly one owner; a second account is inserted directly to prove isolation.
            db.Users.Add(new IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            db.SaveChanges();
            stranger = "someone-else";
        });
        project = Seed(owner, SourceState.Ready);
    }

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    Guid Seed(string ownerId, SourceState state)
    {
        var id = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.Projects.Add(new Project { Id = id, OwnerId = ownerId, Title = "Lesson", State = state });
            db.Sources.Add(new Source { ProjectId = id, DisplayName = "lesson.mp4", Sha256 = Sha, DurationMs = 6000 });
            db.SaveChanges();
        });
        return id;
    }

    void SeedTranscript()
    {
        app.WithDb(db =>
        {
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "model.bin", Language = "en", Timing = "approximate",
                Lines = [new TranscriptLine { Index = 0, StartMs = 0, EndMs = 3000, Available = true, RawText = "Hello.", Text = "Hello." }],
            });
            db.SaveChanges();
        });
    }

    async Task<T> Plans<T>(Func<PlanService, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<PlanService>());
    }

    Task<PlanView> Current() => Plans(async p => (await p.CurrentAsync(owner, project))!);

    static string Hash(string canonical) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));

    // ---- F-004 editing -------------------------------------------------------------------------

    [Test]
    public async Task A_new_ready_project_starts_with_an_all_kept_draft_plan()
    {
        // Act
        var plan = await Current();

        // Assert
        Assert.That(plan.Revision, Is.EqualTo(0));
        Assert.That(plan.Removed, Is.Empty);
        Assert.That(plan.Kept, Is.EqualTo([R(0, 6000)]));
        Assert.That(plan.OutputMs, Is.EqualTo(6000));
        Assert.That(plan.Approval, Is.EqualTo(ApprovalState.Draft));
    }

    [Test]
    public async Task Removing_a_range_saves_a_new_revision_with_the_FRD_fixture_result()
    {
        // Act
        var result = await Plans(p => p.RemoveAsync(owner, project, 0, 1500, 3500));

        // Assert
        Assert.That(result.Error, Is.Null);
        Assert.That(result.Plan!.Revision, Is.EqualTo(1));
        Assert.That(result.Plan.Removed, Is.EqualTo([R(1500, 3500)]));
        Assert.That(result.Plan.Kept, Is.EqualTo([R(0, 1500), R(3500, 6000)]));
        Assert.That(result.Plan.OutputMs, Is.EqualTo(4000));
        Assert.That(await Current(), Is.EqualTo(result.Plan));
    }

    [Test]
    public async Task Overlapping_removals_are_unioned_and_every_edit_is_a_new_revision()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));
        var result = await Plans(p => p.RemoveAsync(owner, project, 1, 1500, 3000));

        Assert.That(result.Plan!.Revision, Is.EqualTo(2));
        Assert.That(result.Plan.Removed, Is.EqualTo([R(1000, 3000)]));
        Assert.That(result.Plan.OutputMs, Is.EqualTo(4000));
        app.WithDb(db => Assert.That(db.PlanRevisions.Count(r => r.ProjectId == project), Is.EqualTo(2)));
    }

    [Test]
    public async Task Restoring_part_of_a_removal_keeps_that_part_again()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 4000));
        var result = await Plans(p => p.RestoreAsync(owner, project, 1, 2000, 3000));

        Assert.That(result.Error, Is.Null);
        Assert.That(result.Plan!.Removed, Is.EqualTo([R(1000, 2000), R(3000, 4000)]));
        Assert.That(result.Plan.Kept, Is.EqualTo([R(0, 1000), R(2000, 3000), R(4000, 6000)]));
    }

    [TestCase(2000, 1000)]   // reversed
    [TestCase(1000, 1000)]   // empty
    [TestCase(-1, 1000)]     // before the source
    [TestCase(5000, 6001)]   // past the end (6000 is exclusive)
    [TestCase(0, 6000)]      // the whole source: nothing would be left
    public async Task Invalid_removals_are_refused_and_the_last_valid_plan_stays(long start, long end)
    {
        // Act
        var result = await Plans(p => p.RemoveAsync(owner, project, 0, start, end));

        // Assert
        Assert.That(result.Error, Is.EqualTo(CheckFields));
        Assert.That(result.Plan, Is.Null);
        Assert.That((await Current()).Revision, Is.EqualTo(0));
    }

    [Test]
    public async Task Removals_that_together_cover_the_whole_source_are_refused()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 0, 3000));
        var result = await Plans(p => p.RemoveAsync(owner, project, 1, 3000, 6000));

        Assert.That(result.Error, Is.EqualTo(CheckFields));
        Assert.That((await Current()).Revision, Is.EqualTo(1));
    }

    [Test]
    public async Task An_edit_made_from_an_older_revision_is_refused()
    {
        // Arrange
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));

        // Act
        var stale = await Plans(p => p.RemoveAsync(owner, project, 0, 4000, 5000));

        // Assert
        Assert.That(stale.Error, Is.EqualTo(Changed));
        Assert.That((await Current()).Removed, Is.EqualTo([R(1000, 2000)]));
    }

    [Test]
    public async Task An_edit_that_changes_nothing_saves_no_revision()
    {
        // Arrange
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 4000));

        // Act
        var inside = await Plans(p => p.RemoveAsync(owner, project, 1, 2000, 3000));
        var keptAlready = await Plans(p => p.RestoreAsync(owner, project, 1, 4500, 5000));

        // Assert
        Assert.That(inside.Plan!.Revision, Is.EqualTo(1));
        Assert.That(keptAlready.Plan!.Revision, Is.EqualTo(1));
        app.WithDb(db => Assert.That(db.PlanRevisions.Count(r => r.ProjectId == project), Is.EqualTo(1)));
    }

    [Test]
    public async Task Another_owner_cannot_see_or_edit_the_plan()
    {
        Assert.That(await Plans(p => p.CurrentAsync(stranger, project)), Is.Null);
        Assert.That((await Plans(p => p.RemoveAsync(stranger, project, 0, 1000, 2000))).Error, Is.EqualTo(NotYours));
        var digest = (await Current()).Digest;
        Assert.That((await Plans(p => p.ApproveAsync(stranger, project, 0, digest, true))).Error, Is.EqualTo(NotYours));
        Assert.That((await Current()).Revision, Is.EqualTo(0));
    }

    [Test]
    public async Task A_rejected_recording_has_no_plan()
    {
        // Arrange
        var rejected = Seed(owner, SourceState.Rejected);

        // Act and assert
        Assert.That(await Plans(p => p.CurrentAsync(owner, rejected)), Is.Null);
        Assert.That((await Plans(p => p.RemoveAsync(owner, rejected, 0, 1000, 2000))).Error, Is.EqualTo(NotYours));
    }

    // ---- F-005 approval ------------------------------------------------------------------------

    [Test]
    public async Task The_digest_is_SHA256_of_the_canonical_snapshot_without_a_transcript()
    {
        // Arrange
        await Plans(p => p.RemoveAsync(owner, project, 0, 1500, 3500));

        // Act
        var expected = Hash(
            "{\"format\":\"roughcut-approval/1\"," +
            "\"source\":{\"sha256\":\"" + Sha + "\",\"durationMs\":6000}," +
            "\"transcript\":{\"state\":\"unavailable\"}," +
            "\"settings\":{}," +
            "\"decisions\":[]," +
            "\"plan\":{\"revision\":1,\"removed\":[[1500,3500]],\"kept\":[[0,1500],[3500,6000]]}," +
            "\"acknowledgements\":{\"sourceContextAndJoinsReviewed\":true}}");

        // Assert
        Assert.That((await Current()).Digest, Is.EqualTo(expected));
    }

    [Test]
    public async Task The_digest_names_the_transcript_revision_when_there_is_one()
    {
        // Arrange
        SeedTranscript();

        // Act
        var expected = Hash(
            "{\"format\":\"roughcut-approval/1\"," +
            "\"source\":{\"sha256\":\"" + Sha + "\",\"durationMs\":6000}," +
            "\"transcript\":{\"state\":\"ready\",\"revision\":1}," +
            "\"settings\":{}," +
            "\"decisions\":[]," +
            "\"plan\":{\"revision\":0,\"removed\":[],\"kept\":[[0,6000]]}," +
            "\"acknowledgements\":{\"sourceContextAndJoinsReviewed\":true}}");

        // Assert
        Assert.That((await Current()).Digest, Is.EqualTo(expected));
    }

    [Test]
    public async Task Approving_the_all_kept_plan_records_who_when_and_the_exact_snapshot()
    {
        var plan = await Current();

        var result = await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, reviewed: true));

        Assert.That(result.Error, Is.Null);
        var approved = await Current();
        Assert.That(approved.Approval, Is.EqualTo(ApprovalState.Approved));
        Assert.That(approved.ApprovalId, Is.EqualTo(result.ApprovalId));

        var snapshot = await Plans(p => p.ApprovedSnapshotAsync(project));
        Assert.That(snapshot, Is.Not.Null);
        Assert.That(snapshot.Id, Is.EqualTo(result.ApprovalId));
        Assert.That(snapshot.ApproverId, Is.EqualTo(owner));
        Assert.That(snapshot.Digest, Is.EqualTo(plan.Digest));
        Assert.That(Hash(snapshot.Snapshot), Is.EqualTo(plan.Digest));
        Assert.That(snapshot.PlanRevision, Is.EqualTo(0));
        Assert.That(DateTime.UtcNow - snapshot.ApprovedAtUtc < TimeSpan.FromMinutes(1), Is.True);
    }

    [Test]
    public async Task Approval_needs_the_review_acknowledgement()
    {
        // Arrange
        var plan = await Current();

        // Act
        var result = await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, reviewed: false));

        // Assert
        Assert.That(result.Error, Is.EqualTo(ReviewFirst));
        Assert.That((await Current()).Approval, Is.EqualTo(ApprovalState.Draft));
        app.WithDb(db => Assert.That(db.Approvals, Is.Empty));
    }

    [Test]
    public async Task Approving_a_plan_that_changed_after_it_was_shown_is_refused()
    {
        // Arrange
        var shown = await Current();
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));

        // Act
        var oldRevision = await Plans(p => p.ApproveAsync(owner, project, 0, shown.Digest, true));
        var newRevisionOldDigest = await Plans(p => p.ApproveAsync(owner, project, 1, shown.Digest, true));

        // Assert
        Assert.That(oldRevision.Error, Is.EqualTo(Changed));
        Assert.That(newRevisionOldDigest.Error, Is.EqualTo(Changed));
        app.WithDb(db => Assert.That(db.Approvals, Is.Empty));
    }

    [Test]
    public async Task A_plan_edit_revokes_the_approval()
    {
        // Arrange
        var plan = await Current();
        await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true));

        // Act
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));

        // Assert
        Assert.That((await Current()).Approval, Is.EqualTo(ApprovalState.Revoked));
        Assert.That(await Plans(p => p.ApprovedSnapshotAsync(project)), Is.Null);
        app.WithDb(db => Assert.That(db.Approvals.Single().RevokedAtUtc, Is.Not.Null));
    }

    [Test]
    public async Task A_transcript_correction_revokes_the_approval_and_the_old_digest()
    {
        SeedTranscript();
        var plan = await Current();
        await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true));

        using (var scope = app.Services.CreateScope())
        {
            var corrected = await scope.ServiceProvider.GetRequiredService<TranscriptService>()
                .CorrectAsync(owner, project, 1, 0, "Hello there.");
            Assert.That(corrected.Error, Is.Null);
        }

        Assert.That((await Current()).Approval, Is.EqualTo(ApprovalState.Revoked));
        Assert.That(await Plans(p => p.ApprovedSnapshotAsync(project)), Is.Null);
        app.WithDb(db => Assert.That(db.Approvals.Single().RevokedAtUtc, Is.Not.Null));
        Assert.That((await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true))).Error, Is.EqualTo(Changed));
    }

    [Test]
    public async Task A_new_transcript_from_a_job_makes_an_older_approval_invalid()
    {
        // Arrange
        var plan = await Current();
        await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true));

        // Act
        SeedTranscript();   // as if a transcription job published revision 1 after approval

        // Assert
        Assert.That((await Current()).Approval, Is.EqualTo(ApprovalState.Revoked));
        Assert.That(await Plans(p => p.ApprovedSnapshotAsync(project)), Is.Null);
    }

    [Test]
    public async Task Reapproving_after_an_edit_approves_the_new_revision()
    {
        // Arrange
        var first = await Current();
        await Plans(p => p.ApproveAsync(owner, project, 0, first.Digest, true));
        var edited = (await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000))).Plan!;

        // Act
        var again = await Plans(p => p.ApproveAsync(owner, project, 1, edited.Digest, true));

        // Assert
        Assert.That(again.Error, Is.Null);
        Assert.That((await Current()).Approval, Is.EqualTo(ApprovalState.Approved));
        Assert.That((await Plans(p => p.ApprovedSnapshotAsync(project)))!.PlanRevision, Is.EqualTo(1));
    }

    // ---- Undo and redo ---------------------------------------------------------------------------

    [Test]
    public async Task Undo_and_redo_step_through_the_owners_edits_as_new_revisions()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));
        var second = await Plans(p => p.RemoveAsync(owner, project, 1, 4000, 5000));
        Assert.That(second.Plan!.CanUndo, Is.True);
        Assert.That(second.Plan.CanRedo, Is.False);

        var undone = await Plans(p => p.UndoAsync(owner, project, 2));
        Assert.That(undone.Error, Is.Null);
        Assert.That(undone.Plan!.Revision, Is.EqualTo(3));
        Assert.That(undone.Plan.Removed, Is.EqualTo([R(1000, 2000)]));
        Assert.That(undone.Plan.CanRedo, Is.True);

        var first = await Plans(p => p.UndoAsync(owner, project, 3));
        Assert.That(first.Plan!.Removed, Is.Empty);
        Assert.That(first.Plan.CanUndo, Is.False);

        var redone = await Plans(p => p.RedoAsync(owner, project, 4));
        Assert.That(redone.Plan!.Revision, Is.EqualTo(5));
        Assert.That(redone.Plan.Removed, Is.EqualTo([R(1000, 2000)]));
        var again = await Plans(p => p.RedoAsync(owner, project, 5));
        Assert.That(again.Plan!.Removed, Is.EqualTo([R(1000, 2000), R(4000, 5000)]));
        Assert.That(again.Plan.CanRedo, Is.False);

        // History is never rewritten: every step is its own immutable revision.
        app.WithDb(db => Assert.That(db.PlanRevisions.Count(r => r.ProjectId == project), Is.EqualTo(6)));
    }

    [Test]
    public async Task A_new_edit_after_undo_drops_the_redo()
    {
        // Arrange
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));
        await Plans(p => p.UndoAsync(owner, project, 1));

        // Act
        var edit = await Plans(p => p.RemoveAsync(owner, project, 2, 3000, 3500));

        // Assert
        Assert.That(edit.Plan!.CanRedo, Is.False);
        var redo = await Plans(p => p.RedoAsync(owner, project, 3));
        Assert.That(redo.Plan!.Revision, Is.EqualTo(3));
        Assert.That(redo.Plan.Removed, Is.EqualTo([R(3000, 3500)]));
    }

    [Test]
    public async Task Undo_with_nothing_to_undo_saves_nothing()
    {
        // Act
        var result = await Plans(p => p.UndoAsync(owner, project, 0));

        // Assert
        Assert.That(result.Error, Is.Null);
        Assert.That(result.Plan!.Revision, Is.EqualTo(0));
        app.WithDb(db => Assert.That(db.PlanRevisions.Count(r => r.ProjectId == project), Is.LessThanOrEqualTo(1)));
    }

    [Test]
    public async Task Undo_from_an_older_revision_is_refused()
    {
        // Arrange
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));
        await Plans(p => p.RemoveAsync(owner, project, 1, 3000, 4000));

        // Act
        var stale = await Plans(p => p.UndoAsync(owner, project, 1));

        // Assert
        Assert.That(stale.Error, Is.EqualTo(Changed));
        Assert.That((await Current()).Revision, Is.EqualTo(2));
    }

    [Test]
    public async Task Undo_revokes_the_approval_like_any_edit()
    {
        // Arrange
        var edited = (await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000))).Plan!;
        await Plans(p => p.ApproveAsync(owner, project, 1, edited.Digest, true));

        // Act
        await Plans(p => p.UndoAsync(owner, project, 1));

        // Assert
        Assert.That((await Current()).Approval, Is.EqualTo(ApprovalState.Revoked));
        Assert.That(await Plans(p => p.ApprovedSnapshotAsync(project)), Is.Null);
    }
}
