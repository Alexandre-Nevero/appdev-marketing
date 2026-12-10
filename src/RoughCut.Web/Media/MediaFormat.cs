using RoughCut.Web.Models;

namespace RoughCut.Web.Media;

// What ffprobe reported about one stream (FRD §5.2 Q:input).
public sealed record ProbedStream(string Type, string Codec)
{
    public int Width { get; init; }
    public int Height { get; init; }
    public int Rotation { get; init; }
    public long StartPts { get; init; }

}

// What ffprobe reported about the whole file.
public sealed record ProbeReport(long Bytes, long DurationMs, IReadOnlyList<ProbedStream> Streams)
{
    // The video stream's time base (e.g. 1/15360) and the timestamp of every video frame, in those ticks.
    // FRD Q:input: judge the frame rate from these, not from the reported or average rate.
    public long TimeBaseNum { get; init; } = 1;
    public long TimeBaseDen { get; init; }
    public IReadOnlyList<long> VideoFramePts { get; init; } = [];

    // The container as ffprobe read it: its demuxer names (one name covers MP4 and QuickTime) and the ISO base
    // media file brands from the ftyp box. Null when the file does not say.
    public string? FormatName { get; init; }
    public string? MajorBrand { get; init; }
    public string? CompatibleBrands { get; init; }
}


// Either Facts (supported) or Rejection (the reason shown to the creator), never both.
public sealed record FormatCheck(MediaFacts? Facts, string? Rejection)
{
    public bool Supported => Rejection is null;
    // Things the creator should know about a supported file, e.g. a subtitle stream that is not kept.
    public IReadOnlyList<string> Notes { get; init; } = [];
}

public static class MediaFormat
{
    public static FormatCheck Check(ProbeReport probe)
    {
        const long MaxBytes = 1_073_741_824;   // FRD Q:input: 1 GiB
        const long MaxDurationMs = 600_000;    // FRD Q:input: 10 minutes

        if (ContainerProblem(probe) is { } container) return Reject(container);
        if (probe.Bytes > MaxBytes) return Reject("It is larger than 1 GiB.");
        if (probe.DurationMs <= 0) return Reject("It has no usable duration.");
        if (probe.DurationMs > MaxDurationMs) return Reject("It is longer than 10 minutes.");

        var video = probe.Streams.Where(s => s.Type == "video").ToList();
        var audio = probe.Streams.Where(s => s.Type == "audio").ToList();

        if (video.Count != 1) return Reject($"It needs exactly one video stream; this file has {video.Count}.");
        if (video[0].Codec != "h264") return Reject($"The video must be H.264; this file uses {video[0].Codec}.");
        if (audio.Count != 1) return Reject($"It needs exactly one audio stream; this file has {audio.Count}.");
        if (audio[0].Codec != "aac") return Reject($"The audio must be AAC; this file uses {audio[0].Codec}.");

        var other = probe.Streams.Where(s => s.Type is not ("video" or "audio")).ToList();
        if (other.FirstOrDefault(s => s.Type != "subtitle") is { } extra)
            return Reject($"It has an extra {extra.Type} stream, which is not supported.");

        var v = video[0];
        if (Math.Max(v.Width, v.Height) > 1920 || Math.Min(v.Width, v.Height) > 1080)
            return Reject($"Its picture is {v.Width}x{v.Height}; the largest supported size is 1920x1080.");
        if (v.Rotation != 0) return Reject($"It is rotated {v.Rotation} degrees; only unrotated video is supported.");
        if (v.StartPts != 0 || audio[0].StartPts != 0) return Reject("It does not start at time zero.");


        if (FrameRateProblem(probe) is { } problem) return Reject(problem);
        IReadOnlyList<string> notes = other.Count > 0 ? ["The subtitle stream is not kept in the rough cut."] : [];
        return new(new MediaFacts(TimeSpan.FromMilliseconds(probe.DurationMs), "H.264", "AAC", 30, v.Width, v.Height), null)
        {
            Notes = notes,
        };

    }
    // MP4 brands (ISO/IEC 14496-12 and -14, plus the AVC and Apple MP4 video brands). A file whose major brand is
    // QuickTime ('qt  ') is a .mov, even when named .mp4; ffprobe reads both with the same demuxer.
    static readonly HashSet<string> Mp4Brands = new(StringComparer.Ordinal)
    {
        "isom", "iso2", "iso3", "iso4", "iso5", "iso6", "mp41", "mp42", "avc1", "M4V",
    };

    // FRD Q:input "One MP4": the container itself, not the file name. A camera may write its own major brand (for
    // example Sony "XAVC") and list MP4 brands as compatible; like any ISO media reader, those count.
    static string? ContainerProblem(ProbeReport probe)
    {
        var demuxers = (probe.FormatName ?? "").Split(',', StringSplitOptions.TrimEntries);
        var brand = probe.MajorBrand?.TrimEnd();
        if (!demuxers.Contains("mp4") || string.IsNullOrEmpty(brand))
            return "It is not an MP4 file.";
        if (brand == "qt") return "It is a QuickTime (.mov) file, not an MP4 file.";
        return Mp4Brands.Contains(brand) || Brands(probe.CompatibleBrands).Any(Mp4Brands.Contains)
            ? null : $"Its MP4 brand '{brand}' is not supported.";
    }

    // ffprobe writes the compatible brands as one string of 4-character codes, e.g. "isomiso2avc1mp41".
    static IEnumerable<string> Brands(string? codes)
    {
        for (var i = 0; codes is not null && i + 4 <= codes.Length; i += 4)
            yield return codes.Substring(i, 4).TrimEnd();
    }

    // Constant 30 fps means every gap between frames is the same, and that gap is exactly 1/30 s.
    static string? FrameRateProblem(ProbeReport probe)
    {
        var pts = probe.VideoFramePts.Order().ToList();   // frames can be listed out of order (B-frames)
        if (pts.Count < 2 || probe.TimeBaseNum <= 0 || probe.TimeBaseDen <= 0 || pts[1] <= pts[0])
            return "Its frame timing could not be read.";

        var gap = pts[1] - pts[0];
        for (var i = 2; i < pts.Count; i++)
            if (pts[i] - pts[i - 1] != gap)
                return "Variable frame rate detected. The supported format needs a constant 30 fps.";

        if (gap * 30 * probe.TimeBaseNum != probe.TimeBaseDen)
        {
            var fps = probe.TimeBaseDen / (double)(gap * probe.TimeBaseNum);
            return $"It runs at {fps:0.##} fps. The supported format needs a constant 30 fps.";
        }
        return null;
    }


    static FormatCheck Reject(string why) => new(null, $"This recording is outside the supported format. {why}");

}

