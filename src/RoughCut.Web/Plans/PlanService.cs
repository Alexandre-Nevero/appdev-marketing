using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Models;

namespace RoughCut.Web.Plans;

// What the cut-plan screen needs. Removed and Kept are the effective plan: manual removals plus decided
// suggestion removals, unioned. Digest is what the approval form sends back (F-005).
public sealed record PlanView(int Revision, long SourceMs, IReadOnlyList<PlanRange> Removed, IReadOnlyList<PlanRange> Kept,
    long OutputMs, ApprovalState Approval, Guid? ApprovalId, string Digest)
{
    public bool Equals(PlanView? other) => other is not null && Revision == other.Revision && SourceMs == other.SourceMs
        && Removed.SequenceEqual(other.Removed) && Kept.SequenceEqual(other.Kept) && OutputMs == other.OutputMs
        && Approval == other.Approval && ApprovalId == other.ApprovalId && Digest == other.Digest;

    public override int GetHashCode() => HashCode.Combine(Revision, Digest);

    public IReadOnlyList<CandidateView> Candidates { get; init; } = [];   // current suggestions, with any decision
    public DetectorSettings? Settings { get; init; }                     // of the latest analysis, if any
}

// Decision is null while the suggestion is pending.
public sealed record CandidateView(Guid Id, CandidateKind Kind, PlanRange? Measured, PlanRange? Proposed,
    PlanRange? Earlier, PlanRange? Later, double? Similarity, string? EarlierText, string? LaterText,
    IReadOnlyList<string> Flags, DecisionChoice? Decision, bool FlagsAcknowledged);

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

    // One saved revision: manual removals and the decisions on current suggestions.
    sealed record Revision(int Number, IReadOnlyList<PlanRange> Manual, IReadOnlyList<PlanDecision> Decisions);

    // Null when the project is not the owner's or its recording was not accepted (ERR-004, nothing revealed).
    public async Task<PlanView?> CurrentAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return null;
        return await ViewAsync(projectId, source, await LatestAsync(db, projectId, cancellation), cancellation);
    }

    public Task<PlanResult> RemoveAsync(string ownerId, Guid projectId, int expectedRevision, long startMs, long endMs,
        CancellationToken cancellation = default) =>
        EditAsync(ownerId, projectId, expectedRevision, new PlanRange(startMs, endMs),
            (removed, range) => PlanMath.Union([.. removed, range]), cancellation);

    // Keeps a manually removed range again; restoring the middle of a removal splits it.
    // A decided suggestion removal stays until its decision changes.
    public Task<PlanResult> RestoreAsync(string ownerId, Guid projectId, int expectedRevision, long startMs, long endMs,
        CancellationToken cancellation = default) =>
        EditAsync(ownerId, projectId, expectedRevision, new PlanRange(startMs, endMs), PlanMath.Subtract, cancellation);

    // Keep, remove, or change a decision on one current suggestion. A removal of a flagged suggestion needs
    // its own acknowledgement (ERR-008); a repeat suggestion never forces choosing one take.
    public async Task<PlanResult> DecideAsync(string ownerId, Guid projectId, int expectedRevision, Guid candidateId,
        DecisionChoice choice, bool acknowledgeFlags, CancellationToken cancellation = default)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return new(null, NotYours);
        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Number != expectedRevision) return new(null, Changed);

        var candidate = await db.Candidates.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == candidateId && c.ProjectId == projectId && !c.Superseded, cancellation);
        if (candidate is null || !Removes(candidate, choice, out var removed)) return new(null, CheckFields);
        if (removed is not null && candidate.Flags.Count > 0 && !acknowledgeFlags) return new(null, ReviewFirst);

        var decision = new PlanDecision
        {
            CandidateId = candidateId,
            Choice = choice,
            RemovedStartMs = removed?.StartMs,
            RemovedEndMs = removed?.EndMs,
            FlagsAcknowledged = removed is not null && acknowledgeFlags,
        };
        var existing = current.Decisions.SingleOrDefault(d => d.CandidateId == candidateId);
        if (existing is not null && existing.Choice == decision.Choice && existing.FlagsAcknowledged == decision.FlagsAcknowledged)
            return new(await ViewAsync(projectId, source, current, cancellation), null);   // nothing changes

        var decisions = current.Decisions.Where(d => d.CandidateId != candidateId).Append(decision).ToList();
        return await SaveAsync(projectId, source, current, current.Manual, decisions, cancellation);
    }

    // Bulk action for pending suggestions: keep them. There is no bulk removal (F-004, BR-001).
    public async Task<PlanResult> KeepPendingAsync(string ownerId, Guid projectId, int expectedRevision,
        CancellationToken cancellation = default)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return new(null, NotYours);
        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Number != expectedRevision) return new(null, Changed);

        var decided = current.Decisions.Select(d => d.CandidateId).ToHashSet();
        var pending = await CurrentCandidates(projectId).Select(c => c.Id).ToListAsync(cancellation);
        var keeps = pending.Where(id => !decided.Contains(id))
            .Select(id => new PlanDecision { CandidateId = id, Choice = DecisionChoice.Keep }).ToList();
        if (keeps.Count == 0) return new(await ViewAsync(projectId, source, current, cancellation), null);

        return await SaveAsync(projectId, source, current, current.Manual, [.. current.Decisions, .. keeps], cancellation);
    }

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
        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Number != expectedRevision) return new(null, Changed);

        var decided = current.Decisions.Select(d => d.CandidateId).ToHashSet();
        if (await CurrentCandidates(projectId).AnyAsync(c => !decided.Contains(c.Id), cancellation))
            return new(null, ReviewFirst);   // pending suggestions: keep or review them first

        var (snapshot, transcript) = await SnapshotAsync(projectId, source, current, cancellation);
        if (PlanSnapshot.Digest(snapshot) != digest) return new(null, Changed);

        var approval = new Approval
        {
            ProjectId = projectId,
            PlanRevision = current.Number,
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
        var view = await ViewAsync(projectId, source, await LatestAsync(db, projectId, cancellation), cancellation);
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

    // Marks suggestions superseded (a newer analysis, transcript or section change replaced them). Their
    // decisions stop applying: the next plan revision drops them, so material is kept, never silently removed.
    // Runs inside the caller's save.
    public static async Task SupersedeAsync(RoughCutDb db, Guid projectId, IReadOnlyCollection<Guid> candidateIds,
        CancellationToken cancellation = default)
    {
        if (candidateIds.Count == 0) return;
        await foreach (var candidate in db.Candidates.Where(c => c.ProjectId == projectId && candidateIds.Contains(c.Id))
                           .AsAsyncEnumerable().WithCancellation(cancellation))
            candidate.Superseded = true;

        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Decisions.Any(d => candidateIds.Contains(d.CandidateId)))
            db.PlanRevisions.Add(NewRevision(projectId, current, current.Manual,
                [.. current.Decisions.Where(d => !candidateIds.Contains(d.CandidateId))]));
        await RevokeApprovalsAsync(db, projectId, cancellation);
    }

    async Task<PlanResult> EditAsync(string ownerId, Guid projectId, int expectedRevision, PlanRange range,
        Func<IReadOnlyList<PlanRange>, PlanRange, IReadOnlyList<PlanRange>> change, CancellationToken cancellation)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return new(null, NotYours);
        if (range.StartMs < 0 || range.EndMs > source.DurationMs || range.StartMs >= range.EndMs) return new(null, CheckFields);

        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Number != expectedRevision) return new(null, Changed);

        var manual = change(current.Manual, range);
        if (manual.SequenceEqual(current.Manual))   // nothing changes: no new revision, approval stays
            return new(await ViewAsync(projectId, source, current, cancellation), null);
        return await SaveAsync(projectId, source, current, manual, current.Decisions, cancellation);
    }

    // Saves the next revision, unless it would leave nothing of the source (ERR-001, last valid plan stays).
    async Task<PlanResult> SaveAsync(Guid projectId, SourceFacts source, Revision current, IReadOnlyList<PlanRange> manual,
        IReadOnlyList<PlanDecision> decisions, CancellationToken cancellation)
    {
        var next = new Revision(current.Number + 1, manual, decisions);
        if (PlanMath.Kept(source.DurationMs, Effective(next)).Count == 0) return new(null, CheckFields);

        db.PlanRevisions.Add(NewRevision(projectId, current, manual, decisions));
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
        return new(await ViewAsync(projectId, source, next, cancellation), null);
    }

    static PlanRevision NewRevision(Guid projectId, Revision current, IReadOnlyList<PlanRange> manual,
        IReadOnlyList<PlanDecision> decisions) => new()
    {
        ProjectId = projectId,
        Number = current.Number + 1,
        BasedOn = current.Number,
        Removed = [.. manual.Select((r, index) => new PlanCut { Index = index, StartMs = r.StartMs, EndMs = r.EndMs })],
        Decisions = [.. decisions.Select(d => new PlanDecision
        {
            CandidateId = d.CandidateId,
            Choice = d.Choice,
            RemovedStartMs = d.RemovedStartMs,
            RemovedEndMs = d.RemovedEndMs,
            FlagsAcknowledged = d.FlagsAcknowledged,
        })],
    };

    // Which source range a choice removes (null for Keep); false when the choice does not fit the suggestion.
    static bool Removes(Candidate candidate, DecisionChoice choice, out PlanRange? removed)
    {
        removed = null;
        switch (candidate.Kind, choice)
        {
            case (_, DecisionChoice.Keep):
                return true;
            case (CandidateKind.Quiet, DecisionChoice.Remove):
                removed = new PlanRange(candidate.ProposedStartMs!.Value, candidate.ProposedEndMs!.Value);
                return true;
            case (CandidateKind.Repeat, DecisionChoice.RemoveEarlierTake):
                removed = new PlanRange(candidate.EarlierStartMs!.Value, candidate.EarlierEndMs!.Value);
                return true;
            case (CandidateKind.Repeat, DecisionChoice.RemoveLaterTake):
                removed = new PlanRange(candidate.LaterStartMs!.Value, candidate.LaterEndMs!.Value);
                return true;
            default:
                return false;
        }
    }

    static IReadOnlyList<PlanRange> Effective(Revision revision) => PlanMath.Union(revision.Manual.Concat(
        revision.Decisions.Where(d => d.RemovedStartMs is not null)
            .Select(d => new PlanRange(d.RemovedStartMs!.Value, d.RemovedEndMs!.Value))));

    async Task<PlanView> ViewAsync(Guid projectId, SourceFacts source, Revision revision, CancellationToken cancellation)
    {
        var removed = Effective(revision);
        var kept = PlanMath.Kept(source.DurationMs, removed);
        var (snapshot, _) = await SnapshotAsync(projectId, source, revision, cancellation);
        var digest = PlanSnapshot.Digest(snapshot);

        var latest = await db.Approvals.AsNoTracking().Where(a => a.ProjectId == projectId)
            .OrderByDescending(a => a.ApprovedAtUtc).FirstOrDefaultAsync(cancellation);
        var state = latest is null ? ApprovalState.Draft
            : latest.RevokedAtUtc is null && latest.Digest == digest ? ApprovalState.Approved
            : ApprovalState.Revoked;

        var decisions = revision.Decisions.ToDictionary(d => d.CandidateId);
        var candidates = await CurrentCandidates(projectId).AsNoTracking().ToListAsync(cancellation);
        var run = await LatestRunAsync(projectId, cancellation);
        return new(revision.Number, source.DurationMs, removed, kept, PlanMath.Total(kept), state,
            state == ApprovalState.Approved ? latest!.Id : null, digest)
        {
            Settings = run is null ? null : new DetectorSettings(run.ThresholdDbfs, run.MinimumMs, run.HandleMs),
            Candidates = [.. candidates
                .OrderBy(c => c.ProposedStartMs ?? c.EarlierStartMs)
                .Select(c => new CandidateView(c.Id, c.Kind,
                    Range(c.MeasuredStartMs, c.MeasuredEndMs), Range(c.ProposedStartMs, c.ProposedEndMs),
                    Range(c.EarlierStartMs, c.EarlierEndMs), Range(c.LaterStartMs, c.LaterEndMs),
                    c.Similarity, c.EarlierText, c.LaterText, c.Flags,
                    decisions.GetValueOrDefault(c.Id)?.Choice, decisions.GetValueOrDefault(c.Id)?.FlagsAcknowledged ?? false))],
        };
    }

    async Task<(string Snapshot, int? Transcript)> SnapshotAsync(Guid projectId, SourceFacts source, Revision revision,
        CancellationToken cancellation)
    {
        var removed = Effective(revision);
        var transcript = await TranscriptRevisionAsync(projectId, cancellation);
        var run = await LatestRunAsync(projectId, cancellation);
        var kinds = await db.Candidates.AsNoTracking().Where(c => c.ProjectId == projectId)
            .ToDictionaryAsync(c => c.Id, c => c.Kind, cancellation);
        var snapshot = PlanSnapshot.Canonical(source.Sha256, source.DurationMs, transcript, revision.Number, removed,
            PlanMath.Kept(source.DurationMs, removed),
            run is null ? null : new SnapshotSettings(run.Number, run.ThresholdDbfs, run.MinimumMs, run.HandleMs),
            [.. revision.Decisions.Select(d => new SnapshotDecision(d.CandidateId,
                kinds.GetValueOrDefault(d.CandidateId) == CandidateKind.Repeat ? "repeat" : "quiet",
                JsonName(d.Choice),
                d.RemovedStartMs is null ? [] : [new PlanRange(d.RemovedStartMs.Value, d.RemovedEndMs!.Value)],
                d.FlagsAcknowledged))]);
        return (snapshot, transcript);
    }

    static string JsonName(DecisionChoice choice) => choice switch
    {
        DecisionChoice.Keep => "keep",
        DecisionChoice.Remove => "remove",
        DecisionChoice.RemoveEarlierTake => "removeEarlierTake",
        _ => "removeLaterTake",
    };

    static PlanRange? Range(long? start, long? end) => start is { } s && end is { } e ? new PlanRange(s, e) : null;

    IQueryable<Candidate> CurrentCandidates(Guid projectId) =>
        db.Candidates.Where(c => c.ProjectId == projectId && !c.Superseded);

    Task<AnalysisRun?> LatestRunAsync(Guid projectId, CancellationToken cancellation) =>
        db.AnalysisRuns.AsNoTracking().Where(r => r.ProjectId == projectId).OrderByDescending(r => r.Number)
            .FirstOrDefaultAsync(cancellation);

    Task<SourceFacts?> SourceAsync(Guid projectId, string? ownerId, CancellationToken cancellation) =>
        (from project in db.Projects
         join source in db.Sources on project.Id equals source.ProjectId
         where project.Id == projectId && project.State == SourceState.Ready && project.Lifecycle == ProjectLifecycle.Active
               && (ownerId == null || project.OwnerId == ownerId)
         select new SourceFacts(source.Sha256, source.DurationMs)).SingleOrDefaultAsync(cancellation);

    static async Task<Revision> LatestAsync(RoughCutDb db, Guid projectId, CancellationToken cancellation)
    {
        var revision = await db.PlanRevisions.AsNoTracking().Include(r => r.Removed).Include(r => r.Decisions)
            .Where(r => r.ProjectId == projectId).OrderByDescending(r => r.Number).FirstOrDefaultAsync(cancellation);
        return revision is null
            ? new(0, [], [])
            : new(revision.Number,
                [.. revision.Removed.OrderBy(c => c.Index).Select(c => new PlanRange(c.StartMs, c.EndMs))],
                revision.Decisions);
    }

    Task<int?> TranscriptRevisionAsync(Guid projectId, CancellationToken cancellation) =>
        db.TranscriptRevisions.Where(r => r.ProjectId == projectId).MaxAsync(r => (int?)r.Number, cancellation);
}
