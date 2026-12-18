namespace RoughCut.Web.Models;

// Source time in integer milliseconds; ranges are half-open [Start, End) (FRD 6.1).
public readonly record struct TimeRange(int Start, int End)
{
    public int Length => End - Start;
}

// ExtraFootage: footage before the first or after the last spoken word.
public enum SuggestionKind { RepeatedTake, QuietSection, ExtraFootage }

// FRD F-004 candidate actions. A repeated take that is Removed keeps UsedTake and removes the other takes.
public enum Decision { Pending, Kept, Removed }

public sealed record Take(int Number, TimeRange Range, string? Words = null);

public sealed record Suggestion(int Number, SuggestionKind Kind, TimeRange Range, Decision Decision, string Reason)
{
    public IReadOnlyList<Take> Takes { get; init; } = [];
    public int? UsedTake { get; init; }

    // The backend candidate this suggestion displays, and whether its flags were acknowledged when removed.
    public Guid? CandidateId { get; init; }
    public bool FlagsAcknowledged { get; init; }

    // Marked to come back to: still pending, nothing removed.
    public bool Later { get; init; }

    // Takes are a repeated take's; a pause or extra footage is one range.
    public bool IsRange => Kind != SuggestionKind.RepeatedTake;

    // What applying this suggestion takes out: the shorter takes for a repeat (all but the last), or the range.
    public int SavesMs => Kind == SuggestionKind.RepeatedTake
        ? Takes.Count > 1 ? Takes.Take(Takes.Count - 1).Sum(t => t.Range.Length) : 0
        : Range.Length;

    // FRD F-003 hint such as "Numbers differ: three, four". A hint, never a verdict.
    public string? Flag { get; init; }

    public IEnumerable<TimeRange> RemovedRanges() =>
        Decision != Decision.Removed ? []
        : IsRange ? [Range]
        : Takes.Where(t => t.Number != UsedTake).Select(t => t.Range);
}

public static class Timeline
{
    // Sorted, nonoverlapping ranges; touching or overlapping ranges become one. Same rule as PlanMath.Union,
    // kept here so the screens can merge manual and suggestion removals before calling Kept.
    public static IReadOnlyList<TimeRange> Normalize(IEnumerable<TimeRange> ranges)
    {
        var merged = new List<TimeRange>();
        foreach (var range in ranges.OrderBy(r => r.Start))
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
                merged[^1] = merged[^1] with { End = Math.Max(merged[^1].End, range.End) };
            else
                merged.Add(range);
        }
        return merged;
    }

    // Normalizes the union of removals, then returns the kept complement in source order.
    public static IReadOnlyList<TimeRange> Kept(int sourceMs, IEnumerable<TimeRange> removed)
    {
        var kept = new List<TimeRange>();
        var at = 0;
        foreach (var r in removed.OrderBy(r => r.Start))
        {
            if (r.Start < 0 || r.End > sourceMs || r.Length <= 0)
                throw new ArgumentException($"Removal {r.Start}-{r.End} ms is outside the {sourceMs} ms source.", nameof(removed));
            if (r.Start > at) kept.Add(new TimeRange(at, r.Start));
            at = Math.Max(at, r.End);
        }
        if (at < sourceMs) kept.Add(new TimeRange(at, sourceMs));
        return kept;
    }

    // 552000 -> "09:12.0"; hours appear only when needed.
    public static string Format(int ms)
    {
        var tenths = (ms + 50) / 100;
        var (h, m, s, t) = (tenths / 36000, tenths / 600 % 60, tenths / 10 % 60, tenths % 10);
        return h > 0 ? $"{h}:{m:00}:{s:00}.{t}" : $"{m:00}:{s:00}.{t}";
    }

    public static string Seconds(int ms) => $"{(ms + 50) / 100 / 10}.{(ms + 50) / 100 % 10} s";
}
