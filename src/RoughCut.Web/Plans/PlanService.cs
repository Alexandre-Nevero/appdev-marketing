using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Data;
using RoughCut.Web.Models;

namespace RoughCut.Web.Plans;

// What the cut-plan screen needs. Digest is what the approval form sends back (F-005).
public sealed record PlanView(int Revision, long SourceMs, IReadOnlyList<PlanRange> Removed, IReadOnlyList<PlanRange> Kept,
    long OutputMs, ApprovalState Approval, Guid? ApprovalId, string Digest)
{
    public bool Equals(PlanView? other) => other is not null && Revision == other.Revision && SourceMs == other.SourceMs
        && Removed.SequenceEqual(other.Removed) && Kept.SequenceEqual(other.Kept) && OutputMs == other.OutputMs
        && Approval == other.Approval && ApprovalId == other.ApprovalId && Digest == other.Digest;

    public override int GetHashCode() => HashCode.Combine(Revision, Digest);
}

public sealed record PlanResult(PlanView? Plan, string? Error);

public sealed record ApprovalResult(Guid? ApprovalId, string? Error);

// F-004 plan editing and F-005 exact-revision approval for the owner (US-005, US-006, US-007).
// Edits never touch the original media: they save the next immutable plan revision and revoke approval.
public sealed class PlanService(RoughCutDb db)
{
    const string CheckFields = "Check the highlighted fields or time ranges.";                // ERR-001
    const string NotYours = "Sign in or open a project you own.";                             // ERR-004
    const string Changed = "This project changed. Review the current version.";               // ERR-005
    const string ReviewFirst = "Keep or review remaining suggestions before approving.";      // ERR-008

    sealed record SourceFacts(string Sha256, long DurationMs);

    // Null when the project is not the owner's or its recording was not accepted (ERR-004, nothing revealed).
    public async Task<PlanView?> CurrentAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return null;
        var (number, removed) = await LatestAsync(projectId, cancellation);
        return await ViewAsync(projectId, source, number, removed, cancellation);
    }

    public Task<PlanResult> RemoveAsync(string ownerId, Guid projectId, int expectedRevision, long startMs, long endMs,
        CancellationToken cancellation = default) =>
        EditAsync(ownerId, projectId, expectedRevision, new PlanRange(startMs, endMs),
            (removed, range) => PlanMath.Union([.. removed, range]), cancellation);

    // Keeps a range again; restoring the middle of a removal splits it.
    public Task<PlanResult> RestoreAsync(string ownerId, Guid projectId, int expectedRevision, long startMs, long endMs,
        CancellationToken cancellation = default) =>
        EditAsync(ownerId, projectId, expectedRevision, new PlanRange(startMs, endMs), PlanMath.Subtract, cancellation);

    // A separate deliberate action. Fails rather than approve a mixture of versions: the plan revision and the
    // snapshot digest the owner saw must both still be current, checked inside one write transaction.
    public async Task<ApprovalResult> ApproveAsync(string ownerId, Guid projectId, int expectedRevision, string digest,
        bool reviewed, CancellationToken cancellation = default)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return new(null, NotYours);
        if (!reviewed) return new(null, ReviewFirst);

        // SQLite BEGIN IMMEDIATE: edits and corrections wait until this approval is saved or refused.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var (number, removed) = await LatestAsync(projectId, cancellation);
        if (number != expectedRevision) return new(null, Changed);

        var transcript = await TranscriptRevisionAsync(projectId, cancellation);
        var snapshot = PlanSnapshot.Canonical(source.Sha256, source.DurationMs, transcript, number, removed,
            PlanMath.Kept(source.DurationMs, removed));
        if (PlanSnapshot.Digest(snapshot) != digest) return new(null, Changed);

        var approval = new Approval
        {
            ProjectId = projectId,
            PlanRevision = number,
            TranscriptRevision = transcript,
            Digest = digest,
            Snapshot = snapshot,
            ApproverId = ownerId,
        };
        db.Approvals.Add(approval);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return new(approval.Id, null);
    }

    // The approval rendering may use: the latest one, not revoked, and still matching the current snapshot.
    public async Task<Approval?> ApprovedSnapshotAsync(Guid projectId, CancellationToken cancellation = default)
    {
        var source = await SourceAsync(projectId, null, cancellation);
        if (source is null) return null;
        var (number, removed) = await LatestAsync(projectId, cancellation);
        var view = await ViewAsync(projectId, source, number, removed, cancellation);
        return view.Approval == ApprovalState.Approved
            ? await db.Approvals.AsNoTracking().SingleAsync(a => a.Id == view.ApprovalId, cancellation)
            : null;
    }

    // Any plan-affecting change calls this inside its own save (F-005: edits revoke approval).
    public static async Task RevokeApprovalsAsync(RoughCutDb db, Guid projectId, CancellationToken cancellation = default)
    {
        var now = DateTime.UtcNow;
        await foreach (var approval in db.Approvals.Where(a => a.ProjectId == projectId && a.RevokedAtUtc == null)
                           .AsAsyncEnumerable().WithCancellation(cancellation))
            approval.RevokedAtUtc = now;
    }

    async Task<PlanResult> EditAsync(string ownerId, Guid projectId, int expectedRevision, PlanRange range,
        Func<IReadOnlyList<PlanRange>, PlanRange, IReadOnlyList<PlanRange>> change, CancellationToken cancellation)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return new(null, NotYours);
        if (range.StartMs < 0 || range.EndMs > source.DurationMs || range.StartMs >= range.EndMs) return new(null, CheckFields);

        var (number, removed) = await LatestAsync(projectId, cancellation);
        if (number != expectedRevision) return new(null, Changed);

        var next = change(removed, range);
        if (next.SequenceEqual(removed))   // nothing changes: no new revision, approval stays
            return new(await ViewAsync(projectId, source, number, removed, cancellation), null);
        if (PlanMath.Kept(source.DurationMs, next).Count == 0) return new(null, CheckFields);   // nothing would be left

        db.PlanRevisions.Add(new PlanRevision
        {
            ProjectId = projectId,
            Number = number + 1,
            BasedOn = number,
            Removed = [.. next.Select((r, index) => new PlanCut { Index = index, StartMs = r.StartMs, EndMs = r.EndMs })],
        });
        await RevokeApprovalsAsync(db, projectId, cancellation);
        try
        {
            await db.SaveChangesAsync(cancellation);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return new(null, Changed);   // another edit saved this revision number first
        }
        return new(await ViewAsync(projectId, source, number + 1, next, cancellation), null);
    }

    async Task<PlanView> ViewAsync(Guid projectId, SourceFacts source, int number, IReadOnlyList<PlanRange> removed,
        CancellationToken cancellation)
    {
        var kept = PlanMath.Kept(source.DurationMs, removed);
        var digest = PlanSnapshot.Digest(PlanSnapshot.Canonical(source.Sha256, source.DurationMs,
            await TranscriptRevisionAsync(projectId, cancellation), number, removed, kept));

        var latest = await db.Approvals.AsNoTracking().Where(a => a.ProjectId == projectId)
            .OrderByDescending(a => a.ApprovedAtUtc).FirstOrDefaultAsync(cancellation);
        var state = latest is null ? ApprovalState.Draft
            : latest.RevokedAtUtc is null && latest.Digest == digest ? ApprovalState.Approved
            : ApprovalState.Revoked;
        return new(number, source.DurationMs, removed, kept, PlanMath.Total(kept), state,
            state == ApprovalState.Approved ? latest!.Id : null, digest);
    }

    Task<SourceFacts?> SourceAsync(Guid projectId, string? ownerId, CancellationToken cancellation) =>
        (from project in db.Projects
         join source in db.Sources on project.Id equals source.ProjectId
         where project.Id == projectId && project.State == SourceState.Ready && (ownerId == null || project.OwnerId == ownerId)
         select new SourceFacts(source.Sha256, source.DurationMs)).SingleOrDefaultAsync(cancellation);

    async Task<(int Number, IReadOnlyList<PlanRange> Removed)> LatestAsync(Guid projectId, CancellationToken cancellation)
    {
        var revision = await db.PlanRevisions.AsNoTracking().Include(r => r.Removed)
            .Where(r => r.ProjectId == projectId).OrderByDescending(r => r.Number).FirstOrDefaultAsync(cancellation);
        return revision is null
            ? (0, [])
            : (revision.Number, [.. revision.Removed.OrderBy(c => c.Index).Select(c => new PlanRange(c.StartMs, c.EndMs))]);
    }

    Task<int?> TranscriptRevisionAsync(Guid projectId, CancellationToken cancellation) =>
        db.TranscriptRevisions.Where(r => r.ProjectId == projectId).MaxAsync(r => (int?)r.Number, cancellation);
}
