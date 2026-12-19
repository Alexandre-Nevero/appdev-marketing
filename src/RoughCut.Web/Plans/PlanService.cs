using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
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
    public bool HasHiddenRemovals { get; init; }
    public bool CanUndo { get; init; }                                     // an owner edit since the last system change
    public bool CanRedo { get; init; }                                     // an undone edit with nothing done since
    public IReadOnlyList<string> Notes { get; init; } = [];                // the latest analysis: what it could not do
    public bool Analyzed { get; init; }                                    // at least one analysis has finished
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
public sealed class PlanService(ApplicationDbContext db)
{
    const string CheckFields = "Check the highlighted fields or time ranges.";                // ERR-001
    const string NotYours = "Sign in or open a project you own.";                             // ERR-004
    const string Changed = "This project changed. Review the current version.";               // ERR-005
    const string ReviewFirst = "Keep or review remaining suggestions before approving.";      // ERR-008
    const string TakeConflict = "A take you chose to keep is removed by another choice. Change one of them first."; // ERR-001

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
        // One write transaction (WriteLock) from the checks to the save: a correction or analysis cannot supersede this
        // suggestion in between, which would save a removal from a suggestion the page no longer shows.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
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
        if (await RemovesAKeptTakeAsync(projectId, decisions, candidateId, cancellation)) return new(null, TakeConflict);
        return await SaveAsync(transaction, projectId, source, current, current.Manual, decisions, cancellation);
    }

    // Bulk action for pending suggestions: keep them. There is no bulk removal (F-004, BR-001).
    public async Task<PlanResult> KeepPendingAsync(string ownerId, Guid projectId, int expectedRevision,
        CancellationToken cancellation = default)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return new(null, NotYours);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Number != expectedRevision) return new(null, Changed);

        var decided = current.Decisions.Where(d => d.Choice != DecisionChoice.Later).Select(d => d.CandidateId).ToHashSet();
        var pending = await CurrentCandidates(projectId).Select(c => c.Id).ToListAsync(cancellation);
        var keeps = pending.Where(id => !decided.Contains(id))
            .Select(id => new PlanDecision { CandidateId = id, Choice = DecisionChoice.Keep }).ToList();
        var later = keeps.Select(k => k.CandidateId).ToHashSet();
        // Nothing pending, and no hidden removal for this keep to drop (SaveAsync drops it): nothing changes.
        if (keeps.Count == 0 && (await HiddenRemovalsAsync(projectId, current.Decisions, cancellation)).Count == 0)
            return new(await ViewAsync(projectId, source, current, cancellation), null);

        return await SaveAsync(transaction, projectId, source, current, current.Manual,
            [.. current.Decisions.Where(d => !later.Contains(d.CandidateId)), .. keeps], cancellation);
    }

    // Steps back to the plan before the owner's last edit, or forward again after an undo. Each step saves the next
    // immutable revision with the earlier content (so history is never rewritten) and revokes approval like any edit.
    // Undo never steps back past a system change (a new analysis, transcript or grouping): decisions it dropped stay dropped.
    public Task<PlanResult> UndoAsync(string ownerId, Guid projectId, int expectedRevision, CancellationToken cancellation = default) =>
        StepAsync(ownerId, projectId, expectedRevision, PlanEditKind.Undo, cancellation);

    public Task<PlanResult> RedoAsync(string ownerId, Guid projectId, int expectedRevision, CancellationToken cancellation = default) =>
        StepAsync(ownerId, projectId, expectedRevision, PlanEditKind.Redo, cancellation);

    async Task<PlanResult> StepAsync(string ownerId, Guid projectId, int expectedRevision, PlanEditKind kind,
        CancellationToken cancellation)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return new(null, NotYours);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Number != expectedRevision) return new(null, Changed);

        var history = await HistoryAsync(projectId, cancellation);
        int? target = kind == PlanEditKind.Undo
            ? history.Undo.Count > 1 ? history.Undo[^2] : null
            : history.Redo.Count > 0 ? history.Redo[^1] : null;
        if (target is null) return new(await ViewAsync(projectId, source, current, cancellation), null);   // nothing to step to

        var content = await RevisionAsync(db, projectId, target.Value, cancellation);
        return await SaveAsync(transaction, projectId, source, current, content.Manual, content.Decisions, cancellation, kind);
    }

    // Replays the revision kinds: Undo holds the revisions whose content the plan has stepped through (the last is the
    // current content), Redo the undone ones, the next to redo last. Revision 0 (nothing removed) starts the history.
    sealed record History(IReadOnlyList<int> Undo, IReadOnlyList<int> Redo);

    async Task<History> HistoryAsync(Guid projectId, CancellationToken cancellation)
    {
        var kinds = await db.PlanRevisions.AsNoTracking().Where(r => r.ProjectId == projectId).OrderBy(r => r.Number)
            .Select(r => new { r.Number, r.Kind }).ToListAsync(cancellation);
        var undo = new List<int> { 0 };
        var redo = new List<int>();
        foreach (var revision in kinds)
        {
            switch (revision.Kind)
            {
                case PlanEditKind.Undo when undo.Count > 1:
                    redo.Add(undo[^1]);
                    undo.RemoveAt(undo.Count - 1);
                    break;
                case PlanEditKind.Redo when redo.Count > 0:
                    undo.Add(redo[^1]);
                    redo.RemoveAt(redo.Count - 1);
                    break;
                case PlanEditKind.System:
                    undo = [revision.Number];
                    redo.Clear();
                    break;
                default:
                    undo.Add(revision.Number);
                    redo.Clear();
                    break;
            }
        }
        return new(undo, redo);
    }

    // A separate deliberate action. Fails rather than approve a mixture of versions: the plan revision and the
    // snapshot digest the owner saw must both still be current, checked inside one write transaction.
    public async Task<ApprovalResult> ApproveAsync(string ownerId, Guid projectId, int expectedRevision, string digest,
        bool reviewed, CancellationToken cancellation = default)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return new(null, NotYours);
        if (!reviewed) return new(null, ReviewFirst);

        // One write transaction (WriteLock): edits and corrections wait until this approval is saved or refused.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        if (!await db.Projects.AnyAsync(p => p.Id == projectId && p.Lifecycle == ProjectLifecycle.Active, cancellation))
            return new(null, NotYours);   // deleted after the first check
        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Number != expectedRevision) return new(null, Changed);

        var decided = current.Decisions.Where(d => d.Choice != DecisionChoice.Later).Select(d => d.CandidateId).ToHashSet();
        if (await CurrentCandidates(projectId).AnyAsync(c => !decided.Contains(c.Id), cancellation))
            return new(null, ReviewFirst);   // pending (or marked for later) suggestions: keep or review them first
        if ((await HiddenRemovalsAsync(projectId, current.Decisions, cancellation)).Count > 0)
            return new(null, ReviewFirst);   // a cut the page does not show is never approved; keeping drops it
        if (await RemovesAKeptTakeAsync(projectId, current.Decisions, null, cancellation)) return new(null, TakeConflict);

        var (snapshot, transcript) = await SnapshotAsync(projectId, source, current, cancellation);
        if (PlanSnapshot.Digest(snapshot) != digest) return new(null, Changed);

        // Approving the same snapshot again is the same approval: a new ID would orphan its render and export.
        var same = await db.Approvals.AsNoTracking()
            .Where(a => a.ProjectId == projectId && a.RevokedAtUtc == null && a.Digest == digest)
            .OrderByDescending(a => a.ApprovedAtUtc).FirstOrDefaultAsync(cancellation);
        if (same is not null) return new(same.Id, null);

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
        if (!await db.SaveIfActiveAsync(projectId, cancellation)) return new(null, NotYours);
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
    public static async Task RevokeApprovalsAsync(ApplicationDbContext db, Guid projectId, CancellationToken cancellation = default)
    {
        var now = DateTime.UtcNow;
        await foreach (var approval in db.Approvals.Where(a => a.ProjectId == projectId && a.RevokedAtUtc == null)
                           .AsAsyncEnumerable().WithCancellation(cancellation))
            approval.RevokedAtUtc = now;
    }

    // Marks suggestions superseded (a newer analysis, transcript or section change replaced them). Their
    // decisions stop applying: the next plan revision drops them, so material is kept, never silently removed.
    // Runs inside the caller's save.
    public static async Task SupersedeAsync(ApplicationDbContext db, Guid projectId, IReadOnlyCollection<Guid> candidateIds,
        CancellationToken cancellation = default)
    {
        if (candidateIds.Count == 0) return;
        await foreach (var candidate in db.Candidates.Where(c => c.ProjectId == projectId && candidateIds.Contains(c.Id))
                           .AsAsyncEnumerable().WithCancellation(cancellation))
            candidate.Superseded = true;

        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Decisions.Any(d => candidateIds.Contains(d.CandidateId)))
            db.PlanRevisions.Add(NewRevision(projectId, current, current.Manual,
                [.. current.Decisions.Where(d => !candidateIds.Contains(d.CandidateId))], PlanEditKind.System));
        await RevokeApprovalsAsync(db, projectId, cancellation);
    }

    // F-005 for grouping: confirming or removing a section changes which takes are compared, so it is saved as the
    // next plan revision (same removals, decisions on the replaced suggestions dropped) and revokes approval. A plan
    // page loaded before it holds an older revision and digest, so its approval form is refused (ERR-005).
    // Runs inside the caller's save; the caller holds the write transaction.
    public static async Task RegroupAsync(ApplicationDbContext db, Guid projectId, IReadOnlyCollection<Guid> replacedCandidates,
        CancellationToken cancellation = default)
    {
        await foreach (var candidate in db.Candidates.Where(c => c.ProjectId == projectId && replacedCandidates.Contains(c.Id))
                           .AsAsyncEnumerable().WithCancellation(cancellation))
            candidate.Superseded = true;

        var current = await LatestAsync(db, projectId, cancellation);
        db.PlanRevisions.Add(NewRevision(projectId, current, current.Manual,
            [.. current.Decisions.Where(d => !replacedCandidates.Contains(d.CandidateId))], PlanEditKind.System));
        await RevokeApprovalsAsync(db, projectId, cancellation);
    }

    async Task<PlanResult> EditAsync(string ownerId, Guid projectId, int expectedRevision, PlanRange range,
        Func<IReadOnlyList<PlanRange>, PlanRange, IReadOnlyList<PlanRange>> change, CancellationToken cancellation)
    {
        var source = await SourceAsync(projectId, ownerId, cancellation);
        if (source is null) return new(null, NotYours);
        if (range.StartMs < 0 || range.EndMs > source.DurationMs || range.StartMs >= range.EndMs) return new(null, CheckFields);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var current = await LatestAsync(db, projectId, cancellation);
        if (current.Number != expectedRevision) return new(null, Changed);

        var manual = change(current.Manual, range);
        if (manual.SequenceEqual(current.Manual))   // nothing changes: no new revision, approval stays
            return new(await ViewAsync(projectId, source, current, cancellation), null);
        return await SaveAsync(transaction, projectId, source, current, manual, current.Decisions, cancellation);
    }

    // Saves the next revision, unless it would leave nothing of the source (ERR-001, last valid plan stays). Runs in
    // the caller's write transaction, begun before its checks, and commits it. Decisions on superseded suggestions
    // are dropped, as SupersedeAsync does: such a decision (saved before decisions and supersession were serialized)
    // would otherwise remove a range the page never shows. Dropping it keeps that material.
    async Task<PlanResult> SaveAsync(IDbContextTransaction transaction, Guid projectId, SourceFacts source, Revision current,
        IReadOnlyList<PlanRange> manual, IReadOnlyList<PlanDecision> decisions, CancellationToken cancellation,
        PlanEditKind kind = PlanEditKind.Edit)
    {
        var superseded = await SupersededAsync(projectId, decisions, cancellation);
        decisions = [.. decisions.Where(d => !superseded.Contains(d.CandidateId))];
        var next = new Revision(current.Number + 1, manual, decisions);
        if (PlanMath.Kept(source.DurationMs, Effective(next)).Count == 0) return new(null, CheckFields);

        db.PlanRevisions.Add(NewRevision(projectId, current, manual, decisions, kind));
        await RevokeApprovalsAsync(db, projectId, cancellation);
        try
        {
            if (!await db.SaveIfActiveAsync(projectId, cancellation)) return new(null, NotYours);
            await transaction.CommitAsync(cancellation);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return new(null, Changed);   // another edit saved this revision number first
        }
        return new(await ViewAsync(projectId, source, next, cancellation), null);
    }

    async Task<HashSet<Guid>> SupersededAsync(Guid projectId, IReadOnlyList<PlanDecision> decisions, CancellationToken cancellation)
    {
        var ids = decisions.Select(d => d.CandidateId).ToList();
        return [.. await db.Candidates.AsNoTracking().Where(c => c.ProjectId == projectId && c.Superseded && ids.Contains(c.Id))
            .Select(c => c.Id).ToListAsync(cancellation)];
    }

    // Removals the plan holds from suggestions superseded since: a cut the page does not show.
    async Task<List<PlanDecision>> HiddenRemovalsAsync(Guid projectId, IReadOnlyList<PlanDecision> decisions,
        CancellationToken cancellation)
    {
        var superseded = await SupersededAsync(projectId, decisions, cancellation);
        return [.. decisions.Where(d => d.RemovedStartMs is not null && superseded.Contains(d.CandidateId))];
    }

    static PlanRevision NewRevision(Guid projectId, Revision current, IReadOnlyList<PlanRange> manual,
        IReadOnlyList<PlanDecision> decisions, PlanEditKind kind = PlanEditKind.Edit) => new()
    {
        ProjectId = projectId,
        Number = current.Number + 1,
        BasedOn = current.Number,
        Kind = kind,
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
            case (_, DecisionChoice.Keep or DecisionChoice.Later):
                return true;
            case (CandidateKind.Quiet or CandidateKind.Trim, DecisionChoice.Remove):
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

    // A removal of a repeated take says the other take stays (BR-003). Keep only declines the suggestion.
    // Pairs are compared one by one (no transitive grouping), so with takes A~B and B~C one choice could
    // remove B while another says "B stays", or the choices together could remove every take. Any choice
    // whose removal overlaps a take another choice keeps is a conflict the owner resolves.
    // With `involving`, only conflicts that include that decision count: a choice that does not add a conflict
    // (for example Keep to resolve one) is never blocked by another conflict saved earlier.
    async Task<bool> RemovesAKeptTakeAsync(Guid projectId, IReadOnlyList<PlanDecision> decisions, Guid? involving,
        CancellationToken cancellation)
    {
        // Every decision in the plan counts, superseded or not: Effective() removes all of their ranges.
        var ids = decisions.Select(d => d.CandidateId).ToList();
        var repeats = await db.Candidates.AsNoTracking()
            .Where(c => c.ProjectId == projectId && c.Kind == CandidateKind.Repeat && ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellation);

        // A quiet removal is a pause, often inside the take that stays; only take removals can drop a kept take.
        var takeRemovals = decisions.Where(d => d.RemovedStartMs is not null && repeats.ContainsKey(d.CandidateId)).ToList();
        var claims = decisions.Where(d => repeats.ContainsKey(d.CandidateId))
            .Select(d => (d.CandidateId, Kept: KeptTakes(repeats[d.CandidateId], d.Choice))).ToList();
        return takeRemovals.Any(d => claims.Any(claim =>
            claim.CandidateId != d.CandidateId
            && (involving is null || involving == d.CandidateId || involving == claim.CandidateId)
            && claim.Kept.Any(take => d.RemovedStartMs < take.EndMs && take.StartMs < d.RemovedEndMs)));
    }

    static PlanRange[] KeptTakes(Candidate repeat, DecisionChoice choice)
    {
        var earlier = new PlanRange(repeat.EarlierStartMs!.Value, repeat.EarlierEndMs!.Value);
        var later = new PlanRange(repeat.LaterStartMs!.Value, repeat.LaterEndMs!.Value);
        return choice switch
        {
            DecisionChoice.RemoveEarlierTake => [later],
            DecisionChoice.RemoveLaterTake => [earlier],
            _ => [],
        };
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
        // An approval of a plan that holds a removal from a superseded suggestion (saved before decisions and
        // supersession were serialized) approved a cut the page never showed: it is not current, so nothing renders
        // or downloads under it.
        var hidden = (await HiddenRemovalsAsync(projectId, revision.Decisions, cancellation)).Count > 0;
        var state = latest is null ? ApprovalState.Draft
            : latest.RevokedAtUtc is null && latest.Digest == digest && !hidden ? ApprovalState.Approved
            : ApprovalState.Revoked;

        var decisions = revision.Decisions.ToDictionary(d => d.CandidateId);
        var candidates = await CurrentCandidates(projectId).AsNoTracking().ToListAsync(cancellation);
        var run = await LatestRunAsync(projectId, cancellation);
        var history = await HistoryAsync(projectId, cancellation);
        return new(revision.Number, source.DurationMs, removed, kept, PlanMath.Total(kept), state,
            state == ApprovalState.Approved ? latest!.Id : null, digest)
        {
            HasHiddenRemovals = hidden,
            CanUndo = history.Undo.Count > 1,
            Notes = run?.Notes ?? [],
            Analyzed = run is not null,
            CanRedo = history.Redo.Count > 0,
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
                kinds.GetValueOrDefault(d.CandidateId) switch
                {
                    CandidateKind.Repeat => "repeat",
                    CandidateKind.Trim => "trim",
                    _ => "quiet",
                },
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
        DecisionChoice.Later => "later",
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

    static async Task<Revision> LatestAsync(ApplicationDbContext db, Guid projectId, CancellationToken cancellation) =>
        Read(await db.PlanRevisions.AsNoTracking().Include(r => r.Removed).Include(r => r.Decisions)
            .Where(r => r.ProjectId == projectId).OrderByDescending(r => r.Number).FirstOrDefaultAsync(cancellation));

    // One saved revision's content; 0 is the implicit empty plan.
    static async Task<Revision> RevisionAsync(ApplicationDbContext db, Guid projectId, int number, CancellationToken cancellation) =>
        number == 0 ? new(0, [], [])
        : Read(await db.PlanRevisions.AsNoTracking().Include(r => r.Removed).Include(r => r.Decisions)
            .SingleAsync(r => r.ProjectId == projectId && r.Number == number, cancellation));

    static Revision Read(PlanRevision? revision)
    {
        return revision is null
            ? new(0, [], [])
            : new(revision.Number,
                [.. revision.Removed.OrderBy(c => c.Index).Select(c => new PlanRange(c.StartMs, c.EndMs))],
                revision.Decisions);
    }

    Task<int?> TranscriptRevisionAsync(Guid projectId, CancellationToken cancellation) =>
        db.TranscriptRevisions.Where(r => r.ProjectId == projectId).MaxAsync(r => (int?)r.Number, cancellation);
}
