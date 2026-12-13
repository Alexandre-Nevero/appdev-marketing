using System.Globalization;
using System.Text;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Analysis;

// F-003 transcript-proposed take markers: finds phrases said again, word by word, and proposes each as a group of takes
// for the owner to confirm or adjust. A proposal cuts and groups nothing until the owner confirms it (BR-001), and the
// number of matching words only orders proposals: it never claims the takes mean the same (BR-002).
//
// Words are compared lowercased, without punctuation and without "um"/"uh". Two patterns:
//  - a restart: the same run of at least RestartMinWords words, one of them not a common word like "the", started again
//    within RestartGapMs after at most RestartMaxBetween other words, or one for a two-word run ("we launched in, sorry,
//    we launched in March"). The first take runs right up to the second, so the fumble and any "uh" go with it; the
//    second take gets as many words.
//  - a repeat: the same run of at least RepeatMinWords words, RepeatMinContent of them not common words, said again
//    within RepeatWithinMs ("the first crude flight of the Orion spacecraft", 39 s apart). Each take is just the run.
// Takes are cut at the quiet points around their words (WordTimes), so removing one never takes material that was not
// said again. Matches that share words become one group of takes (the sample's three attempts).
public static class RetakeProposer
{
    public const int RestartMinWords = 2, RestartMaxBetween = 2, RepeatMinWords = 4, RepeatMinContent = 2;
    public const long RestartGapMs = 3_000, RepeatWithinMs = 60_000;

    // One transcript line as the proposer sees it: unavailable lines and lines without word times are skipped.
    public sealed record Line(int Index, bool Available, IReadOnlyList<TranscriptWord>? Words);

    public sealed record Take(long StartMs, long EndMs, string Text);

    // Key: the takes' ranges. The same transcript revision always gives the same key, so a confirmation names its proposal.
    public sealed record Proposal(string Key, IReadOnlyList<Take> Takes, int MatchedWords);

    // Position: where the word sits among all the words, hesitations included, so a take keeps every word in its range.
    sealed record Word(string Key, bool Content, int Position);

    public static IReadOnlyList<Proposal> Propose(IEnumerable<Line> lines, IReadOnlyList<(long StartMs, long EndMs)> confirmed)
    {
        var all = lines.Where(l => l.Available && l.Words is { Count: > 0 })
            .OrderBy(l => l.Index)
            .SelectMany(l => l.Words!)
            .ToList();
        // The words that are compared: hesitations are skipped, but stay inside the takes around them.
        var words = all.Select((w, position) => (Key: Normalize(w.Text), Position: position))
            .Where(w => w.Key.Length > 0 && !Fillers.Contains(w.Key))
            .Select(w => new Word(w.Key, !CommonWords.Contains(w.Key), w.Position))
            .ToList();
        long Start(int i) => all[words[i].Position].StartMs;
        long End(int i) => all[words[i].Position].EndMs;

        // Every match: two takes as inclusive word ranges, and how many words matched.
        var matches = new List<(Range A, Range B, int Matched)>();
        for (var i = 0; i < words.Count; i++)
        {
            for (var j = i + 1; j < words.Count && Start(j) - Start(i) <= RepeatWithinMs; j++)
            {
                if (words[i].Key != words[j].Key) continue;
                if (i > 0 && words[i - 1].Key == words[j - 1].Key) continue;   // part of a longer match that starts earlier
                var length = 1;
                while (i + length < j && j + length < words.Count && words[i + length].Key == words[j + length].Key) length++;
                var content = words.Skip(i).Take(length).Count(w => w.Content);

                var between = j - (i + length);
                var close = between <= (length > RestartMinWords ? RestartMaxBetween : 1)
                            && Start(j) - End(i + length - 1) <= RestartGapMs;
                // Ranges are positions among all the words, so the first take of a restart ends where the second begins.
                if (close && length >= RestartMinWords && content >= 1)
                    matches.Add((new Range(words[i].Position, words[j].Position - 1),
                        new Range(words[j].Position, words[Math.Min(words.Count - 1, j + (j - i) - 1)].Position), length));
                else if (length >= RepeatMinWords && content >= RepeatMinContent)
                    matches.Add((new Range(words[i].Position, words[i + length - 1].Position),
                        new Range(words[j].Position, words[j + length - 1].Position), length));
            }
        }

        // Matches that share words become one group; within a group, overlapping takes become one take.
        var groups = new List<(List<Range> Takes, int Matched)>();
        foreach (var (a, b, matched) in matches)
        {
            var joined = groups.Where(g => g.Takes.Any(t => t.Overlaps(a) || t.Overlaps(b))).ToList();
            foreach (var group in joined) groups.Remove(group);
            groups.Add((Merge([.. joined.SelectMany(g => g.Takes), a, b]), joined.Select(g => g.Matched).Append(matched).Max()));
        }

        var proposals = new List<Proposal>();
        foreach (var (ranges, matched) in groups)
        {
            var takes = ranges.Select(r => new Take(
                all[r.First].CutBeforeMs,
                all[r.Last].CutAfterMs,
                string.Join(' ', all.Skip(r.First).Take(r.Last - r.First + 1).Select(w => w.Text)))).ToList();
            if (takes.Count < 2 || takes.Any(t => confirmed.Any(c => t.StartMs < c.EndMs && c.StartMs < t.EndMs))) continue;
            proposals.Add(new Proposal(string.Join('|', takes.Select(t => $"{t.StartMs}-{t.EndMs}")), takes, matched));
        }
        return [.. proposals.OrderBy(p => p.Takes[0].StartMs)];
    }

    // The take ranges a proposal key names, or null when it is not a valid multi-take key ("1440-5000|40100-40860").
    public static IReadOnlyList<(long StartMs, long EndMs)>? Ranges(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        var ranges = new List<(long, long)>();
        foreach (var part in key.Split('|'))
        {
            var ends = part.Split('-');
            if (ends.Length != 2 || !long.TryParse(ends[0], NumberStyles.None, CultureInfo.InvariantCulture, out var start)
                || !long.TryParse(ends[1], NumberStyles.None, CultureInfo.InvariantCulture, out var end)
                || end <= start) return null;
            ranges.Add((start, end));
        }
        return ranges.Count >= 2 ? ranges : null;
    }

    readonly record struct Range(int First, int Last)
    {
        public bool Overlaps(Range other) => First <= other.Last && other.First <= Last;
    }

    static List<Range> Merge(IEnumerable<Range> takes)
    {
        var merged = new List<Range>();
        foreach (var take in takes.OrderBy(t => t.First))
        {
            if (merged.Count > 0 && take.First <= merged[^1].Last)
                merged[^1] = merged[^1] with { Last = Math.Max(merged[^1].Last, take.Last) };
            else
                merged.Add(take);
        }
        return merged;
    }

    // Lowercase letters and digits only: "Spacecraft," and "spacecraft" are the same word.
    static string Normalize(string text)
    {
        var key = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormC))
            if (char.IsLetterOrDigit(c)) key.Append(char.ToLowerInvariant(c));
        return key.ToString();
    }

    // Hesitation sounds are never part of a match.
    static readonly HashSet<string> Fillers = ["um", "uh", "er", "erm", "ah", "hmm", "mm", "mhm"];

    // Words too common to show on their own that a phrase was said again. They still count toward a run's length.
    static readonly HashSet<string> CommonWords =
    [
        "a", "an", "the", "and", "or", "but", "so", "of", "to", "in", "on", "at", "for", "with", "by", "from", "as",
        "is", "are", "was", "were", "be", "been", "being", "am", "it", "its", "this", "that", "these", "those",
        "i", "you", "he", "she", "we", "they", "me", "him", "her", "us", "them", "my", "your", "his", "our", "their",
        "do", "does", "did", "have", "has", "had", "will", "would", "can", "could", "should", "may", "might", "must",
        "if", "then", "than", "there", "here", "what", "which", "who", "when", "where", "why", "how", "not", "no",
        "just", "very", "really", "also", "about", "into", "up", "out", "all", "some", "any", "more", "like", "well",
        "yeah", "okay", "ok", "oh", "know", "mean", "kind", "sort", "lot", "going", "get", "got",
    ];
}
