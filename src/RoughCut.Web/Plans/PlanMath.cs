namespace RoughCut.Web.Plans;

// Integer source milliseconds, half-open [StartMs, EndMs) (FRD §6.1).
public readonly record struct PlanRange(long StartMs, long EndMs);

// FRD §6.1: overlapping removals are merged, never summed; kept ranges are their complement, in source order.
public static class PlanMath
{
    // Sorted, nonoverlapping ranges; touching ranges become one.
    public static IReadOnlyList<PlanRange> Union(IEnumerable<PlanRange> ranges)
    {
        var merged = new List<PlanRange>();
        foreach (var range in ranges.OrderBy(r => r.StartMs))
        {
            if (merged.Count > 0 && range.StartMs <= merged[^1].EndMs)
                merged[^1] = merged[^1] with { EndMs = Math.Max(merged[^1].EndMs, range.EndMs) };
            else
                merged.Add(range);
        }
        return merged;
    }

    // Removes `restore` from the removed ranges: a restore in the middle of a removal splits it.
    public static IReadOnlyList<PlanRange> Subtract(IEnumerable<PlanRange> removed, PlanRange restore)
    {
        var left = new List<PlanRange>();
        foreach (var range in Union(removed))
        {
            if (range.StartMs < restore.StartMs) left.Add(range with { EndMs = Math.Min(range.EndMs, restore.StartMs) });
            if (range.EndMs > restore.EndMs) left.Add(range with { StartMs = Math.Max(range.StartMs, restore.EndMs) });
        }
        return left;
    }

    public static IReadOnlyList<PlanRange> Kept(long sourceMs, IEnumerable<PlanRange> removed)
    {
        var kept = new List<PlanRange>();
        long at = 0;
        foreach (var range in Union(removed))
        {
            if (range.StartMs > at) kept.Add(new PlanRange(at, range.StartMs));
            at = Math.Max(at, range.EndMs);
        }
        if (at < sourceMs) kept.Add(new PlanRange(at, sourceMs));
        return kept;
    }

    public static long Total(IEnumerable<PlanRange> ranges) => ranges.Sum(r => r.EndMs - r.StartMs);
}
