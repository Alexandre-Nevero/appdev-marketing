using System.Text;

namespace RoughCut.Web.Analysis;

// Two takes whose words overlap at least the threshold. Indexes are positions in the section's take list.
public readonly record struct TakePair(int Earlier, int Later, double Similarity);

// F-003 repeated-take comparison (FRD §6.1, Q:matching). This measures word overlap, never meaning:
// order, punctuation, negation, numbers and units are kept as they are, and flags are incomplete hints.
public static class Lexical
{
    public const double Threshold = 0.85;   // Q:matching
    public const int LookBack = 3;          // Q:matching: up to 3 preceding takes in the same section

    static readonly char[] Edges = ".,;:!?\"'()[]{}“”‘’…-—".ToCharArray();

    static readonly HashSet<string> Negations =
        ["not", "no", "never", "none", "nothing", "nobody", "nor", "neither", "cannot", "nowhere"];

    static readonly HashSet<string> NumberWords =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
        "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety", "hundred", "thousand",
        "million", "billion", "first", "second", "third", "fourth", "fifth", "half", "quarter", "dozen",
    ];

    static readonly HashSet<string> Units =
    [
        "%", "percent", "ms", "sec", "secs", "seconds", "minute", "minutes", "min", "mins", "hour", "hours",
        "kg", "g", "mg", "lb", "lbs", "km", "cm", "mm", "mile", "miles", "mph", "kph", "ft", "feet", "inch",
        "inches", "ml", "mb", "gb", "kb", "tb", "$", "dollar", "dollars", "euro", "euros", "degrees", "meters", "metres",
    ];

    static readonly HashSet<string> Corrections = ["sorry", "actually", "correction", "wait", "oops", "rather"];

    public static IReadOnlyList<string> Tokens(string text) =>
        text.Normalize(NormalizationForm.FormC).ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // 1 - token edit distance / longer token count. Null when either side has no words (ineligible).
    public static double? Similarity(string a, string b)
    {
        var (x, y) = (Tokens(a), Tokens(b));
        if (x.Count == 0 || y.Count == 0) return null;
        return 1.0 - (double)Distance(x, y) / Math.Max(x.Count, y.Count);
    }

    // Hints only: a missing flag never means the takes say the same thing (BR-002).
    public static IReadOnlyList<string> Flags(string earlier, string later)
    {
        var (a, b) = (Tokens(earlier).Select(Core).ToList(), Tokens(later).Select(Core).ToList());
        var flags = new List<string>();
        Differ(flags, "Negation differs", a.Where(IsNegation), b.Where(IsNegation));
        Differ(flags, "Numbers differ", a.Where(IsNumber), b.Where(IsNumber));
        Differ(flags, "Units differ", a.Where(Units.Contains), b.Where(Units.Contains));
        var laterMarkers = b.Where(Corrections.Contains).Count() + Bigrams(b).Count(p => p == "i mean");
        var earlierMarkers = a.Where(Corrections.Contains).Count() + Bigrams(a).Count(p => p == "i mean");
        if (laterMarkers > earlierMarkers) flags.Add("Possible correction");
        return flags;
    }

    // Pairwise only: a match between 0-1 and 1-2 says nothing about 0-2 (no transitive grouping). threshold 0 pairs every
    // take that has words (a section confirmed from a transcript proposal: the owner's confirmation is the evidence).
    public static IReadOnlyList<TakePair> Pairs(IReadOnlyList<string> takes, double threshold = Threshold)
    {
        var pairs = new List<TakePair>();
        for (var later = 1; later < takes.Count; later++)
            for (var earlier = Math.Max(0, later - LookBack); earlier < later; earlier++)
                if (Similarity(takes[earlier], takes[later]) is { } score && score >= threshold)
                    pairs.Add(new TakePair(earlier, later, score));
        return pairs;
    }

    static int Distance(IReadOnlyList<string> x, IReadOnlyList<string> y)
    {
        var previous = Enumerable.Range(0, y.Count + 1).ToArray();
        var current = new int[y.Count + 1];
        for (var i = 1; i <= x.Count; i++)
        {
            current[0] = i;
            for (var j = 1; j <= y.Count; j++)
                current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1),
                    previous[j - 1] + (x[i - 1] == y[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[y.Count];
    }

    // Lists what is in one take and not the other, earlier take first, e.g. "Numbers differ: three, four".
    static void Differ(List<string> flags, string label, IEnumerable<string> earlier, IEnumerable<string> later)
    {
        var (a, b) = (earlier.ToList(), later.ToList());
        if (a.SequenceEqual(b)) return;
        var onlyA = Without(a, b);
        var onlyB = Without(b, a);
        var shown = onlyA.Concat(onlyB).ToList();
        flags.Add(shown.Count > 0 ? $"{label}: {string.Join(", ", shown)}" : $"{label}: order changed");
    }

    static List<string> Without(List<string> items, List<string> other)
    {
        var left = new List<string>(other);
        var result = new List<string>();
        foreach (var item in items)
            if (!left.Remove(item)) result.Add(item);
        return result;
    }

    static string Core(string token) => token.Trim(Edges);
    static bool IsNegation(string token) => Negations.Contains(token) || token.EndsWith("n't") || token.EndsWith("n’t");
    static bool IsNumber(string token) => token.Any(char.IsDigit) || NumberWords.Contains(token);
    static IEnumerable<string> Bigrams(List<string> tokens) => tokens.Zip(tokens.Skip(1), (x, y) => $"{x} {y}");
}
