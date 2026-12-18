namespace RoughCut.Web.Models;

public enum Step { AddVideo = 0, Source = 1, Plan = 2, Export = 3 }

// FRD F-005 approval states.
public enum ApprovalState { Draft, Approved, Revoked }

public sealed record ProjectContext(string Title, Step Current, string SourceHref, string PlanHref);

public sealed record Section(string Name, TimeRange Range, Guid? Id = null);

public sealed record TranscriptSegment(TimeRange? Range, string Words, bool Uncertain = false, bool Edited = false,
    int? LineIndex = null);

// FRD F-002 transcription states.
public enum TranscriptState { Unavailable, Queued, Running, Ready, Failed }

// Source review and cut-plan review share one plan. Times are source milliseconds.
public sealed record ReviewScreen
{
    public required string Title { get; init; }
    public required int Plan { get; init; }
    public required int SourceMs { get; init; }
    public ApprovalState Approval { get; init; }
    public DateTimeOffset? ApprovedAt { get; init; }
    public string? Digest { get; init; }
    public string? SourceHash { get; init; }
    public string? ExportName { get; init; }
    public int TranscriptRevision { get; init; } = 1;
    public TranscriptState Transcript { get; init; } = TranscriptState.Ready;
    public IReadOnlyList<Section> Sections { get; init; } = [];
    public IReadOnlyList<Suggestion> Suggestions { get; init; } = [];
    public IReadOnlyList<TranscriptSegment> Segments { get; init; } = [];

    // Live screens only: the project and approval they act on, and manual removals (not tied to a suggestion).
    public Guid? ProjectId { get; init; }
    public Guid? ApprovalId { get; init; }
    public IReadOnlyList<TimeRange> ManualRemoved { get; init; } = [];
    public bool HasHiddenRemovals { get; init; }
    public bool CanUndo { get; init; }
    public bool CanRedo { get; init; }
    public bool Analyzed { get; init; }                               // at least one analysis has finished
    public IReadOnlyList<string> AnalysisNotes { get; init; } = [];   // what the latest analysis could not do

    // Live Review Source only: phrases the transcript has more than once (F-003), for the owner to confirm as takes.
    // Confirmable once the latest analysis used ProposalRevision; until then Find suggestions comes first.
    public IReadOnlyList<ProposedRetake> Proposals { get; init; } = [];
    public int? ProposalRevision { get; init; }
    public bool ProposalsConfirmable { get; init; }
    public IReadOnlyList<TimeRange> EditTakes { get; init; } = [];   // a proposal's takes, put in the manual section form
    public int? FocusAt { get; init; }                               // show the suggestion that starts here first

    // A non-happy state the screen must show (PRD 6.1), e.g. "asr-failed" or "stale".
    public string? State { get; init; }
    public string? RevokedBecause { get; init; }

    // Links between the screens; the backend replaces the preview URLs.
    public string SourceHref { get; init; } = "";
    public string PlanHref { get; init; } = "";
    public string ExportHref { get; init; } = "";
    public string? VideoUrl { get; init; }
    public string? PosterUrl { get; init; }   // sample and demo screens: the still shown before the video plays
    public string? PeaksUrl { get; init; }    // sample and demo screens: the waveform (live screens use /Projects/{id}/peaks)

    public int Pending => Suggestions.Count(s => s.Decision == Decision.Pending);
    public IReadOnlyList<TimeRange> Removed =>
        Timeline.Normalize([.. Suggestions.SelectMany(s => s.RemovedRanges()), .. ManualRemoved]);
    public IReadOnlyList<TimeRange> Kept => Timeline.Kept(SourceMs, Removed);
    public int RuntimeMs => Kept.Sum(r => r.Length);

    public ProjectContext Context(Step step) => new(Title, step, SourceHref, PlanHref);

    // The recording drawn to scale: plain material between suggestion and manual-cut pieces, split where
    // sections start. Overlapping marks are clipped so the whole strip always adds up to the source.
    public IReadOnlyList<StripPiece> Pieces()
    {
        var suggestionMarks = Suggestions
            .SelectMany(s => s.IsRange
                ? [new StripPiece(s.Range, s, null, Word(s.Decision))]
                : s.Takes.Select(t => new StripPiece(t.Range, s, t.Number,
                    s.Decision == Decision.Removed ? (t.Number == s.UsedTake ? "kept" : "removed") : Word(s.Decision))));
        var marks = suggestionMarks
            .Concat(ManualRemoved.Select(r => new StripPiece(r, null, null, "removed")))
            .OrderBy(p => p.Range.Start)
            .ThenBy(p => p.Range.End);
        var starts = Sections.Select(x => x.Range.Start).Where(x => x > 0).ToHashSet();
        var pieces = new List<StripPiece>();
        var at = 0;
        void Material(int to)
        {
            foreach (var cut in starts.Where(x => x > at && x < to).Order().Append(to))
            {
                if (cut > at) pieces.Add(new StripPiece(new(at, cut), null, null, "material", starts.Contains(at)));
                at = cut;
            }
        }
        foreach (var mark in marks)
        {
            var start = Math.Max(at, mark.Range.Start);
            var end = Math.Min(SourceMs, mark.Range.End);
            if (end <= start) continue;   // already covered by an earlier mark
            Material(start);
            pieces.Add(mark with { Range = new(start, end), SectionStart = starts.Contains(start) });
            at = end;
        }
        Material(SourceMs);
        return pieces;
    }

    static string Word(Decision d) => d.ToString().ToLowerInvariant();
}

public sealed record StripPiece(TimeRange Range, Suggestion? Suggestion, int? Take, string Decision, bool SectionStart = false);

// One transcript proposal: its takes in source order, each with the words it covers. Key names it in a confirmation.
public sealed record ProposedRetake(string Key, IReadOnlyList<Take> Takes);

// FRD F-007 job states.
public enum JobState { Queued, Running, CancelRequested, Cancelled, Succeeded, Failed }

public sealed record Job(string Name, JobState State, string Detail, DateTimeOffset At);

public sealed record ExportFile(string Name, string Kind, string Size, string Note);

public sealed record ExportScreen
{
    public required ReviewScreen Plan { get; init; }
    public JobState Render { get; init; }
    public int ProcessedMs { get; init; }
    public string? Stage { get; init; }
    public IReadOnlyList<ExportFile> Files { get; init; } = [];
    public IReadOnlyList<Job> Jobs { get; init; } = [];
    public string? State { get; init; }

    // Live screen only: the project and approval it acts on, the job that can be cancelled, and downloads.
    public Guid? ProjectId { get; init; }
    public Guid? ApprovalId { get; init; }
    public Guid? ActiveJobId { get; init; }
    public string? VideoDownloadUrl { get; init; }
    public string? PackageDownloadUrl { get; init; }
    public string? Error { get; init; }

    // Export settings: the source frame, the output heights it can be made at (null: its own size), and the height of
    // the export shown. Started: a render was asked for the current approval.
    public int SourceWidth { get; init; }
    public int SourceHeight { get; init; }
    public IReadOnlyList<int?> Sizes { get; init; } = [null];
    public int? Height { get; init; }
    public bool Started { get; init; }
}

public enum ToolState { Ready, Missing, Unsupported }

public sealed record Tool(string Name, string Role, ToolState State, string Detail);

public sealed record SetupScreen
{
    public IReadOnlyList<Tool> Tools { get; init; } = [];
    public string? Owner { get; init; }
    public bool ManualMode { get; init; }
    public string? State { get; init; }
}
