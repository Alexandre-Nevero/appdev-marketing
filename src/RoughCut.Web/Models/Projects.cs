namespace RoughCut.Web.Models;

public enum SourceState { Uploading, Validating, Preparing, Ready, Rejected }

public sealed record MediaFacts(TimeSpan Duration, string VideoCodec, string AudioCodec, int FramesPerSecond, int Width, int Height);

public sealed record PreparingStatus(JobState State, string Stage, long? ProcessedMs, long DurationMs, string? Error, bool CanRetry);

public sealed record ProjectSummary(
    string Title,
    SourceState State,
    DateTimeOffset ImportedAt,
    MediaFacts? Media = null,
    string? RejectionReason = null,
    string? ReviewUrl = null,
    int? Pending = null,
    Guid Id = default,
    PreparingStatus? Preparing = null,
    RoughCut.Web.Jobs.ProjectProgress? Progress = null)
{
    // One word for the card, its filter and its next action: problem, processing, review or ready.
    public string Status => State switch
    {
        SourceState.Rejected => "problem",
        SourceState.Preparing when Preparing?.Error is not null => "problem",
        SourceState.Ready when Progress is { Ready: false, Retry: not null } => "problem",
        SourceState.Ready when Progress is { Ready: false } => "processing",
        SourceState.Ready when Pending is > 0 => "review",
        SourceState.Ready => "ready",
        _ => "processing",
    };

    // Straight to the editor once there is something to review; otherwise the project's processing page.
    public string Href => Id == Guid.Empty ? ReviewUrl ?? "#"
        : Status is "review" or "ready" ? $"/Projects/{Id}/Review" : $"/Projects/{Id}";
}

// The import form's fields (Title, Consent, Recording) come from ImportViewModel, so the page's tag helpers read its
// annotations and render the same field names the Import action binds. The backend sets Title and Consent again
// when it refuses an import, so typed text survives.
public sealed class ProjectsViewModel : ImportViewModel
{
    public IReadOnlyList<ProjectSummary> Projects { get; init; } = [];
    public ProjectOrder Order { get; init; } = ProjectOrder.Default;   // how Projects is sorted (ProjectSort)
    public bool Uploading { get; init; }   // the dedicated upload page (Projects/New), not the dashboard

    // F-008 deletions that stopped before cleanup finished; each offers a retry.
    public IReadOnlyList<RoughCut.Web.Data.UnfinishedDeletion> UnfinishedDeletions { get; init; } = [];
}
