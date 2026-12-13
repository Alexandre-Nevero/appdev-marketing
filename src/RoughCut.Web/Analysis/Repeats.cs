using RoughCut.Web.Data;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Analysis;

// F-003 repeated-take suggestions for one confirmed section (FRD §6.1, Q:matching). The analysis job and the one-click
// confirmation of a transcript proposal both write them here, so a suggestion reads the same whichever made it.
public static class Repeats
{
    // Each take against up to Lexical.LookBack earlier takes of its section. Takes the owner marked by hand must share
    // Lexical.Threshold of their words; takes confirmed from a proposal need not, because the owner's confirmation is the
    // grouping evidence. Either way the score is only shown, never proof that the takes say the same thing (BR-002).
    // lines: the usable lines of the analysed transcript revision. Every suggestion starts pending (BR-001).
    public static IEnumerable<Candidate> ForSection(Guid projectId, TakeSection section, IReadOnlyList<TranscriptLine> lines)
    {
        var takes = section.Takes.OrderBy(t => t.StartMs).ToList();
        var texts = takes.Select(t => TakeText(lines, t.StartMs, t.EndMs)).ToList();
        foreach (var pair in Lexical.Pairs(texts, section.FromProposal ? 0 : Lexical.Threshold))
        {
            var (earlier, later) = (takes[pair.Earlier], takes[pair.Later]);
            yield return new Candidate
            {
                ProjectId = projectId,
                Kind = CandidateKind.Repeat,
                EarlierTakeId = earlier.Id,
                LaterTakeId = later.Id,
                EarlierStartMs = earlier.StartMs,
                EarlierEndMs = earlier.EndMs,
                LaterStartMs = later.StartMs,
                LaterEndMs = later.EndMs,
                Similarity = pair.Similarity,
                EarlierText = texts[pair.Earlier],
                LaterText = texts[pair.Later],
                Flags = [.. Lexical.Flags(texts[pair.Earlier], texts[pair.Later])],
            };
        }
    }

    // A take's words in transcript order. Where a line has word times, a word counts when the middle of the span between
    // its cut points lies inside the take, so a take can start or end mid-line (a proposed take gets exactly its own
    // words). A line without word times, for example one the owner corrected, counts only when it lies wholly inside.
    public static string TakeText(IEnumerable<TranscriptLine> lines, long startMs, long endMs)
    {
        var words = new List<string>();
        foreach (var line in lines.Where(l => l.Available).OrderBy(l => l.Index))
        {
            if (WordTimes.Parse(line.Words) is { Count: > 0 } timed)
                words.AddRange(timed.Where(w => w.CutBeforeMs + w.CutAfterMs >= 2 * startMs && w.CutBeforeMs + w.CutAfterMs < 2 * endMs)
                    .Select(w => w.Text));
            else if (line.StartMs >= startMs && line.EndMs <= endMs)
                words.Add(line.Text);
        }
        return string.Join(' ', words);
    }
}
