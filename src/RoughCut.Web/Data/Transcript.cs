namespace RoughCut.Web.Data;

// FRD §6.3 "Transcript revision/segment". A revision never changes once saved: a correction is a new revision.
public sealed class TranscriptRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public int Number { get; set; }               // 1, 2, 3 ... per project
    public Guid? JobId { get; set; }              // the transcription job that produced it
    public int? CorrectionOf { get; set; }        // the revision number a correction was made from

    // Provenance (F-002): which tool, build, model and language produced the words and times.
    public required string Tool { get; set; }
    public string? ToolVersion { get; set; }
    public required string Model { get; set; }
    public string? ModelSha256 { get; set; }
    public required string Language { get; set; }
    public required string Timing { get; set; }   // where the times came from; approximate, never a word-level accuracy claim

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<TranscriptLine> Lines { get; set; } = [];
}

// One recognised segment. Times are source milliseconds, half-open [Start, End); null when unusable.
public sealed class TranscriptLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RevisionId { get; set; }
    public int Index { get; set; }
    public long? StartMs { get; set; }
    public long? EndMs { get; set; }
    public bool Available { get; set; }           // false: bad times; kept for reading, excluded from comparison
    public required string RawText { get; set; } // what the tool recognised; never changed
    public required string Text { get; set; }    // what the creator sees, after any corrections
    public bool Edited { get; set; }
    public bool? LowConfidence { get; set; }

    // The recognised words with approximate times and cut points, as JSON (Transcription/WordTimes). Null when whisper
    // gave no usable word times, and after the creator corrects the line's text: the words no longer match it.
    public string? Words { get; set; }
}
