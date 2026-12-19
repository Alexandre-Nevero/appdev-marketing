namespace RoughCut.Web.Data;

// FRD §6.3 "Plan/approval". A plan revision never changes once saved: every edit saves the next one.
// Revision 0 is implicit and never stored: nothing removed, the whole source kept.
public sealed class PlanRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public int Number { get; set; }              // 1, 2, 3 ... per project
    public int BasedOn { get; set; }             // the revision this edit was made from
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public PlanEditKind Kind { get; set; } = PlanEditKind.Edit;   // how this revision came about (undo history)
    public List<PlanCut> Removed { get; set; } = [];   // manual removals: sorted, merged, in source bounds
    public List<PlanDecision> Decisions { get; set; } = [];   // decisions on current candidates (F-003, F-004)
}

// Edit: the owner changed the plan. Undo and Redo: the owner stepped through their own edits. System: a new
// analysis, transcript or section change dropped decisions; undo never steps back past it.
public enum PlanEditKind { Edit, Undo, Redo, System }

// One removed source range, integer milliseconds, half-open [Start, End).
public sealed class PlanCut
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RevisionId { get; set; }
    public int Index { get; set; }
    public long StartMs { get; set; }
    public long EndMs { get; set; }
}

// An owner's explicit approval of one exact snapshot (F-005, FRD §6.2). Snapshot is the canonical text
// that was hashed, kept so rendering uses exactly what was approved.
public sealed class Approval
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public int PlanRevision { get; set; }
    public int? TranscriptRevision { get; set; }   // null: transcript unavailable at approval
    public required string Digest { get; set; }
    public required string Snapshot { get; set; }
    public required string ApproverId { get; set; }
    public DateTime ApprovedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAtUtc { get; set; }
}
