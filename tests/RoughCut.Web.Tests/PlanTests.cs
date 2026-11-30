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
public sealed class PlanTests : IAsyncLifetime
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

    [Fact]
    public async Task A_new_ready_project_starts_with_an_all_kept_draft_plan()
    {
        var plan = await Current();

        Assert.Equal(0, plan.Revision);
        Assert.Empty(plan.Removed);
        Assert.Equal([R(0, 6000)], plan.Kept);
        Assert.Equal(6000, plan.OutputMs);
        Assert.Equal(ApprovalState.Draft, plan.Approval);
    }

    [Fact]
    public async Task Removing_a_range_saves_a_new_revision_with_the_FRD_fixture_result()
    {
        var result = await Plans(p => p.RemoveAsync(owner, project, 0, 1500, 3500));

        Assert.Null(result.Error);
        Assert.Equal(1, result.Plan!.Revision);
        Assert.Equal([R(1500, 3500)], result.Plan.Removed);
        Assert.Equal([R(0, 1500), R(3500, 6000)], result.Plan.Kept);
        Assert.Equal(4000, result.Plan.OutputMs);
        Assert.Equal(result.Plan, await Current());
    }

    [Fact]
    public async Task Overlapping_removals_are_unioned_and_every_edit_is_a_new_revision()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));
        var result = await Plans(p => p.RemoveAsync(owner, project, 1, 1500, 3000));

        Assert.Equal(2, result.Plan!.Revision);
        Assert.Equal([R(1000, 3000)], result.Plan.Removed);
        Assert.Equal(4000, result.Plan.OutputMs);
        app.WithDb(db => Assert.Equal(2, db.PlanRevisions.Count(r => r.ProjectId == project)));
    }

    [Fact]
    public async Task Restoring_part_of_a_removal_keeps_that_part_again()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 4000));
        var result = await Plans(p => p.RestoreAsync(owner, project, 1, 2000, 3000));

        Assert.Null(result.Error);
        Assert.Equal([R(1000, 2000), R(3000, 4000)], result.Plan!.Removed);
        Assert.Equal([R(0, 1000), R(2000, 3000), R(4000, 6000)], result.Plan.Kept);
    }

    [Theory]
    [InlineData(2000, 1000)]   // reversed
    [InlineData(1000, 1000)]   // empty
    [InlineData(-1, 1000)]     // before the source
    [InlineData(5000, 6001)]   // past the end (6000 is exclusive)
    [InlineData(0, 6000)]      // the whole source: nothing would be left
    public async Task Invalid_removals_are_refused_and_the_last_valid_plan_stays(long start, long end)
    {
        var result = await Plans(p => p.RemoveAsync(owner, project, 0, start, end));

        Assert.Equal(CheckFields, result.Error);
        Assert.Null(result.Plan);
        Assert.Equal(0, (await Current()).Revision);
    }

    [Fact]
    public async Task Removals_that_together_cover_the_whole_source_are_refused()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 0, 3000));
        var result = await Plans(p => p.RemoveAsync(owner, project, 1, 3000, 6000));

        Assert.Equal(CheckFields, result.Error);
        Assert.Equal(1, (await Current()).Revision);
    }

    [Fact]
    public async Task An_edit_made_from_an_older_revision_is_refused()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));

        var stale = await Plans(p => p.RemoveAsync(owner, project, 0, 4000, 5000));

        Assert.Equal(Changed, stale.Error);
        Assert.Equal([R(1000, 2000)], (await Current()).Removed);
    }

    [Fact]
    public async Task An_edit_that_changes_nothing_saves_no_revision()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 4000));

        var inside = await Plans(p => p.RemoveAsync(owner, project, 1, 2000, 3000));
        var keptAlready = await Plans(p => p.RestoreAsync(owner, project, 1, 4500, 5000));

        Assert.Equal(1, inside.Plan!.Revision);
        Assert.Equal(1, keptAlready.Plan!.Revision);
        app.WithDb(db => Assert.Equal(1, db.PlanRevisions.Count(r => r.ProjectId == project)));
    }

    [Fact]
    public async Task Another_owner_cannot_see_or_edit_the_plan()
    {
        Assert.Null(await Plans(p => p.CurrentAsync(stranger, project)));
        Assert.Equal(NotYours, (await Plans(p => p.RemoveAsync(stranger, project, 0, 1000, 2000))).Error);
        var digest = (await Current()).Digest;
        Assert.Equal(NotYours, (await Plans(p => p.ApproveAsync(stranger, project, 0, digest, true))).Error);
        Assert.Equal(0, (await Current()).Revision);
    }

    [Fact]
    public async Task A_rejected_recording_has_no_plan()
    {
        var rejected = Seed(owner, SourceState.Rejected);

        Assert.Null(await Plans(p => p.CurrentAsync(owner, rejected)));
        Assert.Equal(NotYours, (await Plans(p => p.RemoveAsync(owner, rejected, 0, 1000, 2000))).Error);
    }

    // ---- F-005 approval ------------------------------------------------------------------------

    [Fact]
    public async Task The_digest_is_SHA256_of_the_canonical_snapshot_without_a_transcript()
    {
        await Plans(p => p.RemoveAsync(owner, project, 0, 1500, 3500));

        var expected = Hash(
            "{\"format\":\"roughcut-approval/1\"," +
            "\"source\":{\"sha256\":\"" + Sha + "\",\"durationMs\":6000}," +
            "\"transcript\":{\"state\":\"unavailable\"}," +
            "\"settings\":{}," +
            "\"decisions\":[]," +
            "\"plan\":{\"revision\":1,\"removed\":[[1500,3500]],\"kept\":[[0,1500],[3500,6000]]}," +
            "\"acknowledgements\":{\"sourceContextAndJoinsReviewed\":true}}");

        Assert.Equal(expected, (await Current()).Digest);
    }

    [Fact]
    public async Task The_digest_names_the_transcript_revision_when_there_is_one()
    {
        SeedTranscript();

        var expected = Hash(
            "{\"format\":\"roughcut-approval/1\"," +
            "\"source\":{\"sha256\":\"" + Sha + "\",\"durationMs\":6000}," +
            "\"transcript\":{\"state\":\"ready\",\"revision\":1}," +
            "\"settings\":{}," +
            "\"decisions\":[]," +
            "\"plan\":{\"revision\":0,\"removed\":[],\"kept\":[[0,6000]]}," +
            "\"acknowledgements\":{\"sourceContextAndJoinsReviewed\":true}}");

        Assert.Equal(expected, (await Current()).Digest);
    }

    [Fact]
    public async Task Approving_the_all_kept_plan_records_who_when_and_the_exact_snapshot()
    {
        var plan = await Current();

        var result = await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, reviewed: true));

        Assert.Null(result.Error);
        var approved = await Current();
        Assert.Equal(ApprovalState.Approved, approved.Approval);
        Assert.Equal(result.ApprovalId, approved.ApprovalId);

        var snapshot = await Plans(p => p.ApprovedSnapshotAsync(project));
        Assert.NotNull(snapshot);
        Assert.Equal(result.ApprovalId, snapshot.Id);
        Assert.Equal(owner, snapshot.ApproverId);
        Assert.Equal(plan.Digest, snapshot.Digest);
        Assert.Equal(plan.Digest, Hash(snapshot.Snapshot));
        Assert.Equal(0, snapshot.PlanRevision);
        Assert.True(DateTime.UtcNow - snapshot.ApprovedAtUtc < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task Approval_needs_the_review_acknowledgement()
    {
        var plan = await Current();

        var result = await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, reviewed: false));

        Assert.Equal(ReviewFirst, result.Error);
        Assert.Equal(ApprovalState.Draft, (await Current()).Approval);
        app.WithDb(db => Assert.Empty(db.Approvals));
    }

    [Fact]
    public async Task Approving_a_plan_that_changed_after_it_was_shown_is_refused()
    {
        var shown = await Current();
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));

        var oldRevision = await Plans(p => p.ApproveAsync(owner, project, 0, shown.Digest, true));
        var newRevisionOldDigest = await Plans(p => p.ApproveAsync(owner, project, 1, shown.Digest, true));

        Assert.Equal(Changed, oldRevision.Error);
        Assert.Equal(Changed, newRevisionOldDigest.Error);
        app.WithDb(db => Assert.Empty(db.Approvals));
    }

    [Fact]
    public async Task A_plan_edit_revokes_the_approval()
    {
        var plan = await Current();
        await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true));

        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));

        Assert.Equal(ApprovalState.Revoked, (await Current()).Approval);
        Assert.Null(await Plans(p => p.ApprovedSnapshotAsync(project)));
        app.WithDb(db => Assert.NotNull(db.Approvals.Single().RevokedAtUtc));
    }

    [Fact]
    public async Task A_transcript_correction_revokes_the_approval_and_the_old_digest()
    {
        SeedTranscript();
        var plan = await Current();
        await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true));

        using (var scope = app.Services.CreateScope())
        {
            var corrected = await scope.ServiceProvider.GetRequiredService<TranscriptService>()
                .CorrectAsync(owner, project, 1, 0, "Hello there.");
            Assert.Null(corrected.Error);
        }

        Assert.Equal(ApprovalState.Revoked, (await Current()).Approval);
        Assert.Null(await Plans(p => p.ApprovedSnapshotAsync(project)));
        app.WithDb(db => Assert.NotNull(db.Approvals.Single().RevokedAtUtc));
        Assert.Equal(Changed, (await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true))).Error);
    }

    [Fact]
    public async Task A_new_transcript_from_a_job_makes_an_older_approval_invalid()
    {
        var plan = await Current();
        await Plans(p => p.ApproveAsync(owner, project, 0, plan.Digest, true));

        SeedTranscript();   // as if a transcription job published revision 1 after approval

        Assert.Equal(ApprovalState.Revoked, (await Current()).Approval);
        Assert.Null(await Plans(p => p.ApprovedSnapshotAsync(project)));
    }

    [Fact]
    public async Task Reapproving_after_an_edit_approves_the_new_revision()
    {
        var first = await Current();
        await Plans(p => p.ApproveAsync(owner, project, 0, first.Digest, true));
        var edited = (await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000))).Plan!;

        var again = await Plans(p => p.ApproveAsync(owner, project, 1, edited.Digest, true));

        Assert.Null(again.Error);
        Assert.Equal(ApprovalState.Approved, (await Current()).Approval);
        Assert.Equal(1, (await Plans(p => p.ApprovedSnapshotAsync(project)))!.PlanRevision);
    }
}
