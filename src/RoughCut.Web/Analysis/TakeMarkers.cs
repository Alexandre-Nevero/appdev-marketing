using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Analysis;

// One timed transcript line, in source order.
public sealed record MarkerLine(PlanRange Range, string Text);

// FRD F-003: "Transcript/pause boundaries may propose take markers; the user must confirm or adjust them."
// A proposal is only a starting point for SectionService.ConfirmAsync; it is never stored or acted on.
public static class TakeMarkers
{
    // Team rule (the specs give none): a line restarts a take when its first OpeningWords words equal those
    // of one of the Lexical.LookBack lines before it, using the same words as lexical matching (case ignored,
    // punctuation kept). Whole-line similarity misses ordinary restarts ("... Take 1." / "... Take 2." = 0.80).
    public const int OpeningWords = 3;

    // Each proposal is a section: its takes as source ranges, in order. A take runs from its first line to
    // the next restart; the last take spans as many lines as the take before it, up to the transcript end.
    public static IReadOnlyList<IReadOnlyList<PlanRange>> Propose(IReadOnlyList<MarkerLine> lines)
    {
        var openings = lines.Select(l => Opening(l.Text)).ToList();
        var sections = new List<(List<int> Starts, int End)>();

        for (var j = 1; j < lines.Count; j++)
        {
            if (openings[j] is null) continue;
            var i = Enumerable.Range(Math.Max(0, j - Lexical.LookBack), j - Math.Max(0, j - Lexical.LookBack))
                .Reverse().FirstOrDefault(k => openings[k] == openings[j], -1);   // the nearest earlier match
            if (i < 0) continue;

            if (sections.Count > 0 && sections[^1].Starts[^1] == i)
            {
                // Another attempt after the latest take: the section grows by one take.
                var starts = sections[^1].Starts;
                starts.Add(j);
                sections[^1] = (starts, Math.Min(lines.Count, j + (j - i)));
            }
            else if (sections.Count == 0 || i >= sections[^1].End)
                sections.Add(([i, j], Math.Min(lines.Count, j + (j - i))));
            // Otherwise the match lies inside an already proposed take: no overlapping section.
        }

        var proposals = new List<IReadOnlyList<PlanRange>>();
        foreach (var (starts, end) in sections)
        {
            var takes = starts.Select((start, k) => new PlanRange(lines[start].Range.StartMs,
                k + 1 < starts.Count ? lines[starts[k + 1]].Range.StartMs : lines[end - 1].Range.EndMs)).ToList();
            if (RenderPlan.IsValid(long.MaxValue, takes)) proposals.Add(takes);   // odd line times: no proposal
        }
        return proposals;
    }

    static string? Opening(string text)
    {
        var words = Lexical.Tokens(text);
        return words.Count >= OpeningWords ? string.Join(' ', words.Take(OpeningWords)) : null;
    }
}
