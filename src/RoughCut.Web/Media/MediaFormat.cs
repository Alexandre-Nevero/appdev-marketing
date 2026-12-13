using RoughCut.Web.Models;

namespace RoughCut.Web.Media;

// What ffprobe reported about one stream (FRD §5.2 Q:input).
public sealed record ProbedStream(string Type, string Codec)
{
    public int Width { get; init; }
    public int Height { get; init; }
    public int Rotation { get; init; }
    public long StartPts { get; init; }
    public string? PixFmt { get; init; }
    public int? BitsPerRawSample { get; init; }
    public string? ColorTransfer { get; init; }
    public string? ColorPrimaries { get; init; }
    public string? ColorSpace { get; init; }
    public string? ColorRange { get; init; }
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

public enum ImportDecision { FastPath, NeedsNormalize, Rejected }

// Short probe summary of an uploaded original that needs normalization into a 30 fps working copy.
public sealed record OriginalFacts(
    long DurationMs,
    string VideoCodec,
    string AudioCodec,
    double AverageFps,
    int Width,
    int Height,
    int Rotation,
    bool IsQuickTime,
    bool NeedsBt601To709,
    bool IsFullRange,
    string Summary);

public sealed record ImportCheck(
    ImportDecision Decision,
    MediaFacts? Facts,
    OriginalFacts? Original,
    string? Rejection,
    IReadOnlyList<string> Notes)
{
    public bool Accepted => Decision != ImportDecision.Rejected;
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


    // Tested-list import check (FRD F-001, Q:input): decides whether the upload passes straight through
    // (FastPath: already passes Check and is 8-bit SDR BT.709/untagged limited-range), needs a queued
    // Normalize job (NeedsNormalize), or is refused with a plain reason (Rejected).
    public static ImportCheck CheckImport(ProbeReport probe)
    {
        const long MaxBytes = 1_073_741_824;   // FRD Q:input: 1 GiB
        const long MaxDurationMs = 600_000;    // FRD Q:input: 10 minutes

        if (ImportContainerProblem(probe, out var isQuickTime) is { } container) return RejectImport(container);
        if (probe.Bytes > MaxBytes) return RejectImport("It is larger than 1 GiB.");
        if (probe.DurationMs <= 0) return RejectImport("It has no usable duration.");
        if (probe.DurationMs > MaxDurationMs) return RejectImport("It is longer than 10 minutes.");

        var video = probe.Streams.Where(s => s.Type == "video").ToList();
        var audio = probe.Streams.Where(s => s.Type == "audio").ToList();

        if (video.Count == 0) return RejectImport("It has no video stream.");
        var v = video[0];
        if (v.Codec is not ("h264" or "hevc"))
            return RejectImport($"The video must be H.264 or HEVC; this file uses {v.Codec}.");
        if (audio.Count == 0) return RejectImport("It has no audio stream.");
        if (audio[0].Codec != "aac")
            return RejectImport($"The audio must be AAC; this file uses {audio[0].Codec}.");

        if (ColorAndDepthProblem(v) is { } colorProblem) return RejectImport(colorProblem);

        if (v.Width <= 0 || v.Height <= 0)
            return RejectImport("Its picture size could not be read.");
        if (Math.Max(v.Width, v.Height) > 3840 || Math.Min(v.Width, v.Height) > 2160)
            return RejectImport($"Its picture is {v.Width}x{v.Height}; the largest supported size is 3840x2160.");

        var averageFps = AverageFrameRate(probe);
        if (averageFps is null) return RejectImport("Its frame timing could not be read.");
        if (averageFps.Value < 23.0 || averageFps.Value > 61.0)
            return RejectImport($"It runs at {averageFps.Value:0.##} fps; supported recordings are between 23 and 61 fps.");

        var isBt601 = IsBt601(v.ColorSpace);
        var isFullRange = IsFullRange(v);
        var strict = Check(probe);
        if (strict.Supported && !isBt601 && !isFullRange)
            return new(ImportDecision.FastPath, strict.Facts, null, null, strict.Notes);

        var notes = new List<string>();
        if (probe.Streams.Any(s => s.Type == "subtitle"))
            notes.Add("The subtitle stream is not kept in the rough cut.");
        var codecName = v.Codec == "hevc" ? "HEVC" : "H.264";
        var summary = $"{codecName}, {v.Width}x{v.Height}, {averageFps.Value:0.##} fps"
            + (v.Rotation != 0 ? $", rotated {v.Rotation}°" : "")
            + (isBt601 ? ", BT.601" : "");
        var original = new OriginalFacts(
            probe.DurationMs, codecName, "AAC", averageFps.Value, v.Width, v.Height, v.Rotation,
            isQuickTime, isBt601, isFullRange, summary);
        return new(ImportDecision.NeedsNormalize, null, original, null, notes);
    }

    public static bool IsBt601(string? colorSpace) =>
        colorSpace is "bt470bg" or "smpte170m";

    public static bool IsFullRange(ProbedStream video) =>
        string.Equals(video.ColorRange, "pc", StringComparison.OrdinalIgnoreCase)
        || string.Equals(video.PixFmt, "yuvj420p", StringComparison.OrdinalIgnoreCase)
        || string.Equals(video.PixFmt, "yuvj422p", StringComparison.OrdinalIgnoreCase)
        || string.Equals(video.PixFmt, "yuvj444p", StringComparison.OrdinalIgnoreCase);

    static string? ImportContainerProblem(ProbeReport probe, out bool isQuickTime)
    {
        isQuickTime = false;
        var demuxers = (probe.FormatName ?? "").Split(',', StringSplitOptions.TrimEntries);
        var brand = probe.MajorBrand?.TrimEnd();
        if ((!demuxers.Contains("mp4") && !demuxers.Contains("mov")) || string.IsNullOrEmpty(brand))
            return "It is not an MP4 or MOV file.";
        if (brand == "qt")
        {
            isQuickTime = true;
            return null;
        }
        return Mp4Brands.Contains(brand) || Brands(probe.CompatibleBrands).Any(Mp4Brands.Contains)
            ? null : $"Its container brand '{brand}' is not supported.";
    }

    static string? ColorAndDepthProblem(ProbedStream video)
    {
        var transfer = video.ColorTransfer?.Trim().ToLowerInvariant();
        if (transfer is "smpte2084" or "arib-std-b67")
            return "HDR video is not supported. Turn off HDR video in your camera settings, then record again.";

        if (video.BitsPerRawSample > 8 || IsHighBitDepthPixFmt(video.PixFmt))
            return "HDR video (more than 8-bit colour) is not supported. Turn off HDR video in your camera settings, then record again.";

        var space = video.ColorSpace?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(space) && space is not ("unknown" or "bt709" or "bt470bg" or "smpte170m"))
            return $"HDR or unsupported colour space ({video.ColorSpace}) is not supported. Turn off HDR video in your camera settings, then record again.";

        return null;
    }

    static bool IsHighBitDepthPixFmt(string? pixFmt)
    {
        if (string.IsNullOrWhiteSpace(pixFmt)) return false;
        var fmt = pixFmt.ToLowerInvariant();
        return fmt.Contains("10le") || fmt.Contains("10be") || fmt.Contains("12le") || fmt.Contains("12be")
            || fmt.Contains("14le") || fmt.Contains("14be") || fmt.Contains("16le") || fmt.Contains("16be")
            || fmt.StartsWith("p010", StringComparison.Ordinal) || fmt.StartsWith("p016", StringComparison.Ordinal);
    }

    static double? AverageFrameRate(ProbeReport probe)
    {
        var pts = probe.VideoFramePts.Order().ToList();
        if (pts.Count < 2 || probe.TimeBaseNum <= 0 || probe.TimeBaseDen <= 0 || pts[^1] <= pts[0])
            return null;
        var spanSeconds = (pts[^1] - pts[0]) * (double)probe.TimeBaseNum / probe.TimeBaseDen;
        return spanSeconds > 0 ? (pts.Count - 1) / spanSeconds : null;
    }

    static FormatCheck Reject(string why) => new(null, $"This recording is outside the supported format. {why}");

    static ImportCheck RejectImport(string why) => new(ImportDecision.Rejected, null, null, $"This recording is outside the supported format. {why}", []);

}

