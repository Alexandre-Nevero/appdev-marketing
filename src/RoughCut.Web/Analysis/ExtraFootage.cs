using RoughCut.Web.Data;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Analysis;

// "Extra footage": the part of a recording before the first spoken word and after the last one, such as settling in or
// reaching to stop the camera. Found from the transcript's word times, so a noisy start (which the low-volume detector
// misses) still counts. Like every suggestion it only proposes; nothing comes out unless the owner chooses it (BR-001).
public static class ExtraFootage
{
    public const long MinimumMs = 1500;   // shorter lead-ins and tails are normal breathing room
    public const long LeadMs = 250;       // kept before the first word
    public const long TailMs = 400;       // kept after the last word

    public sealed record Span(long SilentStartMs, long SilentEndMs, long ProposedStartMs, long ProposedEndMs);

    // lines: the usable lines of one transcript revision. Empty when nothing was said, or the speech fills the recording.
    public static IReadOnlyList<Span> Find(IEnumerable<TranscriptLine> lines, long durationMs)
    {
        var spoken = lines.Where(l => l.Available && Said(l.Text)).Select(Bounds).Where(b => b is not null)
            .Select(b => b!.Value).ToList();
        if (spoken.Count == 0 || durationMs <= 0) return [];

        var first = Math.Clamp(spoken.Min(b => b.Start), 0, durationMs);
        var last = Math.Clamp(spoken.Max(b => b.End), 0, durationMs);
        var spans = new List<Span>();
        if (first >= MinimumMs)
            spans.Add(new(0, first, 0, first - LeadMs));
        if (durationMs - last >= MinimumMs)
            spans.Add(new(last, durationMs, last + TailMs, durationMs));
        return spans;
    }

    // Whisper writes non-speech as bracketed tags such as [BLANK_AUDIO] or (music).
    static bool Said(string text)
    {
        var t = text.Trim();
        return t.Length > 0 && !(t.StartsWith('[') && t.EndsWith(']')) && !(t.StartsWith('(') && t.EndsWith(')'));
    }

    static (long Start, long End)? Bounds(TranscriptLine line)
    {
        if (WordTimes.Parse(line.Words) is { Count: > 0 } words)
            return (words[0].CutBeforeMs, words[^1].CutAfterMs);
        return line.StartMs is { } start && line.EndMs is { } end && end > start ? (start, end) : null;
    }
}
