using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RoughCut.Web.Jobs;

namespace RoughCut.Web.Media;

// ERR-006: a configured local tool is missing. The caller decides how to tell the creator.
public sealed class ToolUnavailableException(string message) : Exception(message);

// Runs the configured ffprobe on one private file and turns its output into a ProbeReport (FRD §5.3).
// Fixed executable path, arguments passed one by one (no shell), output capped, time limited.
public sealed class MediaProbe(IOptions<LocalToolsOptions> tools)
{
    // ffprobe output larger than this is treated as unreadable media; tests lower it.
    public int MaxOutputChars { get; init; } = 16 * 1024 * 1024;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(900);   // FRD Q:jobs: 900 s per child process

    // Returns null when ffprobe cannot read the file as media (not a video, damaged, unreadable).
    // A job passes its watch so this ffprobe is recorded like its other tools (an import has no job yet).
    public async Task<ProbeReport?> ProbeAsync(string path, CancellationToken cancellation = default, ToolWatch? watch = null)
    {
        var ffprobe = tools.Value.FfprobePath;
        if (string.IsNullOrWhiteSpace(ffprobe) || !File.Exists(ffprobe))
            throw new ToolUnavailableException("ffprobe is not configured, or the configured file does not exist.");

        var start = new ProcessStartInfo(ffprobe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("-v");
        start.ArgumentList.Add("error");
        start.ArgumentList.Add("-of");
        start.ArgumentList.Add("json");
        start.ArgumentList.Add("-show_entries");
        start.ArgumentList.Add("format=size,duration,format_name:format_tags=major_brand,compatible_brands"
            + ":stream=index,codec_type,codec_name,width,height,time_base,start_pts,pix_fmt,bits_per_raw_sample,color_transfer,color_primaries,color_space,color_range"
            + ":stream_side_data=rotation"
            + ":packet=stream_index,pts");
        start.ArgumentList.Add("file:" + Path.GetFullPath(path));   // "file:" so a name is never read as an option or a URL

        using var process = Process.Start(start) ?? throw new ToolUnavailableException("ffprobe could not be started.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(Timeout);
        // Stopped on cancel or time limit with its exit observed, as every job tool is (ToolProcess.SuperviseAsync).
        return await ToolProcess.SuperviseAsync(process, watch, async () =>
        {
            // Read both outputs at the same time; an unread, full error pipe would make ffprobe hang.
            var output = ReadCappedAsync(process.StandardOutput, MaxOutputChars, limit.Token);
            var errors = ReadCappedAsync(process.StandardError, MaxOutputChars, limit.Token);
            await process.WaitForExitAsync(limit.Token);
            var json = await output;
            await errors;
            return process.ExitCode == 0 && json is not null ? Parse(json) : null;
        });
    }

    // Returns null if the output is bigger than the cap; the caller treats that as unreadable. Past the cap the
    // rest is still read to the end and dropped: a full, unread pipe would block ffprobe until the time limit.
    static async Task<string?> ReadCappedAsync(StreamReader reader, int maxChars, CancellationToken cancellation)
    {
        var text = new StringBuilder();
        var buffer = new char[81920];
        var over = false;
        int read;
        while ((read = await reader.ReadAsync(buffer, cancellation)) > 0)
        {
            if (over) continue;
            if (text.Length + read > maxChars)
            {
                over = true;
                text.Clear();
                continue;
            }
            text.Append(buffer, 0, read);
        }
        return over ? null : text.ToString();
    }

    public static ProbeReport? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("format", out var format) || !root.TryGetProperty("streams", out var streamList))
                return null;

            var bytes = long.Parse(Text(format, "size") ?? "0", CultureInfo.InvariantCulture);
            var seconds = decimal.Parse(Text(format, "duration") ?? "0", CultureInfo.InvariantCulture);

            var streams = new List<ProbedStream>();
            int? videoIndex = null;
            long timeBaseNum = 1, timeBaseDen = 0;
            foreach (var s in streamList.EnumerateArray())
            {
                var type = Text(s, "codec_type") ?? "unknown";
                streams.Add(new ProbedStream(type, Text(s, "codec_name") ?? "unknown")
                {
                    Width = Number(s, "width"),
                    Height = Number(s, "height"),
                    Rotation = s.TryGetProperty("side_data_list", out var side)
                        ? side.EnumerateArray().Select(d => Number(d, "rotation")).FirstOrDefault(r => r != 0)
                        : 0,
                    StartPts = s.TryGetProperty("start_pts", out var startPts) ? startPts.GetInt64() : 0,
                    PixFmt = Text(s, "pix_fmt"),
                    BitsPerRawSample = NullableNumber(s, "bits_per_raw_sample"),
                    ColorTransfer = Text(s, "color_transfer"),
                    ColorPrimaries = Text(s, "color_primaries"),
                    ColorSpace = Text(s, "color_space"),
                    ColorRange = Text(s, "color_range"),
                });

                if (type == "video" && videoIndex is null)
                {
                    videoIndex = Number(s, "index");
                    var timeBase = (Text(s, "time_base") ?? "0/0").Split('/');
                    timeBaseNum = long.Parse(timeBase[0], CultureInfo.InvariantCulture);
                    timeBaseDen = long.Parse(timeBase[1], CultureInfo.InvariantCulture);
                }
            }

            List<long> framePts = [];
            if (root.TryGetProperty("packets", out var packets))
                foreach (var p in packets.EnumerateArray())
                    if (Number(p, "stream_index") == videoIndex && p.TryGetProperty("pts", out var pts))
                        framePts.Add(pts.GetInt64());

            var tags = format.TryGetProperty("tags", out var t) ? t : default;
            return new ProbeReport(bytes, (long)Math.Round(seconds * 1000), streams)
            {
                FormatName = Text(format, "format_name"),
                MajorBrand = tags.ValueKind == JsonValueKind.Object ? Text(tags, "major_brand") : null,
                CompatibleBrands = tags.ValueKind == JsonValueKind.Object ? Text(tags, "compatible_brands") : null,
                TimeBaseNum = timeBaseNum,
                TimeBaseDen = timeBaseDen,
                VideoFramePts = framePts,
            };
        }
        catch (Exception e) when (e is JsonException or FormatException or OverflowException
                                     or InvalidOperationException or IndexOutOfRangeException)
        {
            return null;   // output that is not what we expect is treated as unreadable media
        }
    }

    static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetString() : null;

    static int Number(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetInt32() : 0;

    static int? NullableNumber(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return null;
    }
}
