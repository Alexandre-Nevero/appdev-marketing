using RoughCut.Web.Models;

namespace RoughCut.Web.Media;

// What ffprobe reported about one stream (FRD §5.2 Q:input).
public sealed record ProbedStream(string Type, string Codec)
{
    public int Width { get; init; }
    public int Height { get; init; }
}

// What ffprobe reported about the whole file.
public sealed record ProbeReport(long Bytes, long DurationMs, IReadOnlyList<ProbedStream> Streams);

// Either Facts (supported) or Rejection (the reason shown to the creator), never both.
public sealed record FormatCheck(MediaFacts? Facts, string? Rejection)
{
    public bool Supported => Rejection is null;
}

public static class MediaFormat
{
    public static FormatCheck Check(ProbeReport probe)
    {
        var video = probe.Streams.Where(s => s.Type == "video").ToList();
        var audio = probe.Streams.Where(s => s.Type == "audio").ToList();

        if (video.Count != 1) return Reject($"It needs exactly one video stream; this file has {video.Count}.");
        if (video[0].Codec != "h264") return Reject($"The video must be H.264; this file uses {video[0].Codec}.");
        if (audio.Count != 1) return Reject($"It needs exactly one audio stream; this file has {audio.Count}.");
        if (audio[0].Codec != "aac") return Reject($"The audio must be AAC; this file uses {audio[0].Codec}.");

        var v = video[0];
        return new(new MediaFacts(TimeSpan.FromMilliseconds(probe.DurationMs), "H.264", "AAC", 30, v.Width, v.Height), null);
    }

    static FormatCheck Reject(string why) => new(null, $"This recording is outside the supported format. {why}");
}

