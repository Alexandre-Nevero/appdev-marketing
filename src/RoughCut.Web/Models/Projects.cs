namespace RoughCut.Web.Models;

public enum SourceState { Uploading, Validating, Ready, Rejected }

public sealed record MediaFacts(TimeSpan Duration, string VideoCodec, string AudioCodec, int FramesPerSecond, int Width, int Height);

public sealed record ProjectSummary(
    string Title,
    SourceState State,
    DateTimeOffset ImportedAt,
    MediaFacts? Media = null,
    string? RejectionReason = null,
    string? ReviewUrl = null,
    int? Pending = null);

public sealed class ProjectsViewModel
{
    public IReadOnlyList<ProjectSummary> Projects { get; init; } = [];

    // Import form fields; the backend sets them again when it refuses an import so typed text survives.
    public string? Title { get; set; }
    public bool Consent { get; set; }
}
