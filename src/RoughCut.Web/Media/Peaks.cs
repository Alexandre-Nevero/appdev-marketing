using System.Runtime.InteropServices;
using RoughCut.Web.Jobs;

namespace RoughCut.Web.Media;

// The editor's waveform: the loudest sample in each 25 ms of the recording, scaled to 0-255. Worked out once with FFmpeg
// and kept beside the working copy (sources/{project}/peaks.bin), so it is removed with the project (F-008).
public static class Peaks
{
    public const int PerSecond = 40;
    const int SampleRate = 8000;
    const int Bucket = SampleRate / PerSecond;

    public static async Task<byte[]?> ForAsync(string? ffmpeg, string workingCopy, CancellationToken cancellation)
    {
        var folder = Path.GetDirectoryName(workingCopy)!;
        var cache = Path.Combine(folder, "peaks.bin");
        if (File.Exists(cache) && File.GetLastWriteTimeUtc(cache) >= File.GetLastWriteTimeUtc(workingCopy))
            return await File.ReadAllBytesAsync(cache, cancellation);
        if (string.IsNullOrWhiteSpace(ffmpeg) || !File.Exists(ffmpeg) || !File.Exists(workingCopy)) return null;

        var raw = Path.Combine(folder, $"peaks-{Guid.NewGuid():N}.raw");
        try
        {
            var exit = await ToolProcess.RunAsync(ffmpeg,
                ["-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-i", workingCopy,
                 "-vn", "-ac", "1", "-ar", SampleRate.ToString(), "-f", "s16le", raw],
                new CappedLog(maxBytes: 16 * 1024), cancellation);
            if (exit != 0 || !File.Exists(raw)) return null;
            var peaks = Compute(MemoryMarshal.Cast<byte, short>(await File.ReadAllBytesAsync(raw, cancellation)));
            var staged = cache + $".{Guid.NewGuid():N}";
            await File.WriteAllBytesAsync(staged, peaks, cancellation);
            File.Move(staged, cache, overwrite: true);
            return peaks;
        }
        finally
        {
            try { File.Delete(raw); } catch (IOException) { }
        }
    }

    // Peak per bucket on a square-root scale, so quiet speech still shows against a loud laugh.
    public static byte[] Compute(ReadOnlySpan<short> samples)
    {
        var peaks = new byte[(samples.Length + Bucket - 1) / Bucket];
        for (var i = 0; i < peaks.Length; i++)
        {
            var max = 0;
            var end = Math.Min(samples.Length, (i + 1) * Bucket);
            for (var j = i * Bucket; j < end; j++) max = Math.Max(max, Math.Abs((int)samples[j]));
            peaks[i] = (byte)Math.Round(Math.Sqrt(Math.Min(max, 32767) / 32767.0) * 255);
        }
        return peaks;
    }
}
