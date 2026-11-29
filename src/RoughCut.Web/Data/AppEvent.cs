namespace RoughCut.Web.Data;

// PRD §6.5 event taxonomy. Local records only.
public enum EventKind
{
    ImportValidated, ImportRejected,
    AnalysisCompleted, AnalysisFailed,
    SuggestionKept, SuggestionRemoved,
    PlanApproved, PlanRevoked,
    RenderCompleted, RenderFailed, RenderCancelled,
    ExportDownloaded,
    CleanupCompleted, CleanupFailed,
}

// One local event: what happened, to which project, how long it took and how many.
// Deliberately no free-text field, so titles, file names, transcripts and media can never be logged here.
public sealed class AppEvent
{
    public long Id { get; set; }
    public EventKind Kind { get; set; }
    public string? OwnerId { get; set; }
    public Guid? ProjectId { get; set; }
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
    public long? DurationMs { get; set; }
    public int? Count { get; set; }
}
