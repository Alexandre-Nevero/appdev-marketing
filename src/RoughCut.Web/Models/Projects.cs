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
    PreparingStatus? Preparing = null);

public sealed class ProjectsViewModel
{
    public IReadOnlyList<ProjectSummary> Projects { get; init; } = [];

    // F-008 deletions that stopped before cleanup finished; each offers a retry.
    public IReadOnlyList<RoughCut.Web.Data.UnfinishedDeletion> UnfinishedDeletions { get; init; } = [];

    // Import form fields; the backend sets them again when it refuses an import so typed text survives.
    public string? Title { get; set; }
    public bool Consent { get; set; }
}
