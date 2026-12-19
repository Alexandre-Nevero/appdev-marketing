using System.Globalization;
using RoughCut.Web.Media;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Rendering;

// Where one kept source range lands in the rough cut. Integer milliseconds, half-open [start, end).
public readonly record struct MappedRange(long SourceStartMs, long SourceEndMs, long OutputStartMs, long OutputEndMs);

// F-006 render inputs, built only from the approved snapshot's kept ranges (FRD §6.1).
public static class RenderPlan
{
    // Re-encode matching audio and video intervals, reset timestamps and concatenate them in source order.
    // Audio and video use the same boundaries. Only numbers from the snapshot go into the graph.
    // height: scale the joined video down to this frame height (width keeps the aspect ratio, rounded to even).
    public static string Filter(IReadOnlyList<PlanRange> kept, int? height = null)
    {
        var parts = new List<string>();
        var frames = Frames(kept);
        for (var i = 0; i < frames.Count; i++)
        {
            var (first, end) = frames[i];
            parts.Add($"[0:v]trim=start_frame={first}:end_frame={end},setpts=PTS-STARTPTS[v{i}]");
            parts.Add($"[0:a]atrim=start={Seconds(first)}:end={Seconds(end)},asetpts=PTS-STARTPTS[a{i}]");
        }
        var inputs = string.Concat(Enumerable.Range(0, frames.Count).Select(i => $"[v{i}][a{i}]"));
        if (height is { } h)
        {
            parts.Add($"{inputs}concat=n={frames.Count}:v=1:a=1[joined][a]");
            parts.Add($"[joined]scale=-2:{h.ToString(CultureInfo.InvariantCulture)}:flags=lanczos[v]");
        }
        else
            parts.Add($"{inputs}concat=n={frames.Count}:v=1:a=1[v][a]");
        return string.Join(';', parts);
    }

    // For kept range i, output offset is the sum of the earlier kept durations.
    public static IReadOnlyList<MappedRange> Map(IReadOnlyList<PlanRange> kept)
    {
        var map = new List<MappedRange>();
        long offset = 0;
        foreach (var range in kept)
        {
            var length = range.EndMs - range.StartMs;
            map.Add(new MappedRange(range.StartMs, range.EndMs, offset, offset + length));
            offset += length;
        }
        return map;
    }

    // Only positive, in-bounds, source-ordered, nonoverlapping ranges may be rendered (BR-003).
    public static bool IsValid(long sourceMs, IReadOnlyList<PlanRange> kept)
    {
        if (kept.Count == 0) return false;
        long at = 0;
        foreach (var range in kept)
        {
            if (range.StartMs < at || range.EndMs <= range.StartMs || range.EndMs > sourceMs) return false;
            at = range.EndMs;
        }
        return true;
    }

    // Whole frames of the 30 fps source for each kept range, end exclusive. Lengths are rounded on the running total, not
    // range by range, so drift does not grow with the number of cuts: half a frame, or up to one when the last range runs to
    // the end of the source. A range under half a frame may vanish.
    static List<(long First, long End)> Frames(IReadOnlyList<PlanRange> kept)
    {
        var frames = new List<(long, long)>();
        foreach (var range in Map(kept))
        {
            var first = Frame(range.SourceStartMs);
            var count = Frame(range.OutputEndMs) - Frame(range.OutputStartMs);
            if (count > 0) frames.Add((first, first + count));
        }
        return frames;
    }

    static long Frame(long ms) => (ms * 30 + 500) / 1000;

    static string Seconds(long frame) => (frame / 30m).ToString("0.000000", CultureInfo.InvariantCulture);
}

// Q:render and BR-006 checks on the probed render: what is wrong with it, if anything.
public static class RenderCheck
{
    public const long FrameMs = 34;   // within one frame at 30 fps (33.3 ms, rounded up)

    public static IReadOnlyList<string> Problems(ProbeReport report, long expectedMs)
    {
        var problems = new List<string>();
        var streams = report.Streams.Select(s => $"{s.Type}:{s.Codec}").Order().ToList();
        if (!streams.SequenceEqual(["audio:aac", "video:h264"]))
            problems.Add($"Unexpected streams in the render: {string.Join(", ", streams)}.");
        if (Math.Abs(report.DurationMs - expectedMs) > FrameMs)
            problems.Add($"Render is {report.DurationMs} ms; the approved plan needs {expectedMs} ms.");
        return problems;
    }
}
