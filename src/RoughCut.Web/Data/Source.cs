namespace RoughCut.Web.Data;

// FRD §6.3 "Source" record: the working copy (existing columns) and the immutable uploaded original.
public sealed class Source
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }

    public required string DisplayName { get; set; }   // the uploaded file name only, never a path
    public string? StoredPath { get; set; }            // working copy path; null while Preparing or when Rejected; equals OriginalPath on fast path
    public required string Sha256 { get; set; }        // working copy hash (holds original hash while Preparing)
    public long Bytes { get; set; }

    // The uploaded original, kept untouched. On fast path OriginalPath equals StoredPath.
    public string? OriginalPath { get; set; }
    public string? OriginalSha256 { get; set; }
    public string? OriginalSummary { get; set; }       // short probe summary of the original when normalized

    // Probed facts of the working copy (DurationMs holds original duration while Preparing).
    public long DurationMs { get; set; }
    public string? VideoCodec { get; set; }
    public string? AudioCodec { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int FramesPerSecond { get; set; }

    public string? Rejection { get; set; }              // ERR-002 text shown to the creator, when rejected
    public List<string> Notes { get; set; } = [];      // disclosures, e.g. a subtitle stream that is not kept
}
