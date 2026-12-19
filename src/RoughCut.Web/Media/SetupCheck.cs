using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Models;

namespace RoughCut.Web.Media;

// PRD §6.1/§6.3 Setup screen: are FFmpeg, whisper.cpp and the speech model ready? (FRD §5.1)
// Fills the frontend's SetupScreen. Checks the configured paths; FFmpeg and FFprobe that are not configured were
// looked up on PATH when the app started (ToolSearch), and the row says where they were found.
public sealed partial class SetupCheck(IOptions<LocalToolsOptions> tools, ApplicationDbContext db)
{
    // The FRD names no minimum. 6 matches what the Setup page and README already tell creators.
    public const int MinimumFfmpegMajor = 6;

    public async Task<SetupScreen> CheckAsync(string? ownerName = null, CancellationToken cancellation = default)
    {
        var options = tools.Value;
        var ffmpeg = FfmpegRow(
            await FirstLineAsync(options.FfmpegPath, "-version", cancellation),
            await FirstLineAsync(options.FfprobePath, "-version", cancellation));
        if (ffmpeg.State != ToolState.Missing && (options.FfmpegFromPath || options.FfprobeFromPath))
            ffmpeg = ffmpeg with { Detail = $"{ffmpeg.Detail} Found on PATH: {(options.FfmpegFromPath ? options.FfmpegPath : options.FfprobePath)}" };
        var whisper = WhisperRow(await FirstLineAsync(options.WhisperCliPath, "--version", cancellation));
        var model = await ModelRowAsync(options.WhisperModelPath, options.WhisperModelSha256, cancellation);

        return new SetupScreen
        {
            Tools = [ffmpeg, whisper, model],
            // The signed-in creator is shown by name; only the fallback (no request user) reads the one account.
            Owner = ownerName ?? await db.Users.Select(u => u.UserName).FirstOrDefaultAsync(cancellation),
            // US-003: with FFmpeg but no working transcription, the creator reviews manually.
            ManualMode = ffmpeg.State == ToolState.Ready && (whisper.State != ToolState.Ready || model.State != ToolState.Ready),
        };
    }

    // The nav's quick look: is any tool or the model file not there? Only checks that the files exist (no processes,
    // no hashing), so it is cheap on every page. Versions and the checksum are left to the Setup page itself.
    public static bool AnyMissing(LocalToolsOptions tools) =>
        new[] { tools.FfmpegPath, tools.FfprobePath, tools.WhisperCliPath, tools.WhisperModelPath }
            .Any(path => string.IsNullOrWhiteSpace(path) || !File.Exists(path));

    public static Tool FfmpegRow(string? ffmpegLine, string? ffprobeLine)
    {
        const string name = "FFmpeg", role = "Cuts and renders video";
        if (ffmpegLine is null || ffprobeLine is null)
            return new(name, role, ToolState.Missing, "Not found on this computer.");

        var (ffmpeg, ffprobe) = (FfmpegVersion(ffmpegLine), FfmpegVersion(ffprobeLine));
        if (ffmpeg is null || ffprobe is null)
            return new(name, role, ToolState.Unsupported, "The version could not be read. Cutlist needs FFmpeg 6.0 or later.");
        if (ffmpeg.Major < MinimumFfmpegMajor || ffprobe.Major < MinimumFfmpegMajor)
            return new(name, role, ToolState.Unsupported, $"Version {ffmpeg.ToString(2)} found. Cutlist needs FFmpeg 6.0 or later.");
        return new(name, role, ToolState.Ready, $"Version {ffmpeg.ToString(2)}, with FFprobe {ffprobe.ToString(2)}.");
    }

    public static Tool WhisperRow(string? versionLine)
    {
        const string name = "whisper.cpp", role = "Writes the transcript";
        if (versionLine is null)
            return new(name, role, ToolState.Missing, "Not installed. Transcription is off; manual review still works.");
        var match = WhisperVersionPattern().Match(versionLine);
        return new(name, role, ToolState.Ready, match.Success ? $"Version {match.Groups[1].Value}." : "Installed.");
    }

    static async Task<Tool> ModelRowAsync(string? path, string? expectedSha256, CancellationToken cancellation)
    {
        const string name = "Speech model";
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return new(name, "Whisper model", ToolState.Missing, "Not downloaded. Downloading is a one-time setup step.");

        var role = $"{Path.GetFileName(path)}, {new FileInfo(path).Length / 1_000_000} MB";
        if (string.IsNullOrWhiteSpace(expectedSha256))
            return new(name, role, ToolState.Unsupported, "No checksum is recorded for this model, so it cannot be verified.");

        await using var file = File.OpenRead(path);
        var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellation));
        return actual == expectedSha256.ToLowerInvariant()
            ? new(name, role, ToolState.Ready, "Checksum verified.")
            : new(name, role, ToolState.Unsupported, "Its checksum does not match the recorded model. Download it again.");
    }

    static Version? FfmpegVersion(string line)
    {
        var match = FfmpegVersionPattern().Match(line);
        return match.Success ? new Version(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value)) : null;
    }

    // Runs "<tool> <argument>" safely (fixed path, no shell, 10 s limit) and returns its first line, or null.
    static async Task<string?> FirstLineAsync(string? path, string argument, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;

        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(argument);

        using var process = Process.Start(start);
        if (process is null) return null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var errors = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            var text = await output + "\n" + await errors;
            return process.ExitCode == 0
                ? text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0)
                : null;
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            return null;
        }
    }

    [GeneratedRegex(@"version n?(\d+)\.(\d+)")]
    private static partial Regex FfmpegVersionPattern();

    [GeneratedRegex(@"version:?\s*(\d+\.\d+(?:\.\d+)?)")]
    private static partial Regex WhisperVersionPattern();
}
