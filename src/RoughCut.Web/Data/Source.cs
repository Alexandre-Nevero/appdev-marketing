namespace RoughCut.Web.Data;

// FRD §6.3 "Source" record: the one original recording of a project.
public sealed class Source
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }

    public required string DisplayName { get; set; }   // the uploaded file name only, never a path
    public string? StoredPath { get; set; }            // generated private path; null when nothing was kept
    public required string Sha256 { get; set; }
    public long Bytes { get; set; }

    // Probed facts, filled when the recording is supported.
    public long DurationMs { get; set; }
    public string? VideoCodec { get; set; }
    public string? AudioCodec { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int FramesPerSecond { get; set; }

    public string? Rejection { get; set; }              // ERR-002 text shown to the creator, when rejected
    public List<string> Notes { get; set; } = [];      // disclosures, e.g. a subtitle stream that is not kept
}
