using Microsoft.Extensions.Configuration;

namespace RoughCut.Web.Tests;

// Shared by real-media tests. Tool paths come from an environment variable, otherwise from this
// computer's user secrets for RoughCut.Web (LocalTools:*, task 0.2), otherwise from PATH where that makes sense.
// The app looks FFmpeg up on PATH by itself too (Media/ToolSearch); TestApp turns that off, so in tests only these
// choices apply.
static class TestTools
{
    static readonly IConfiguration Secrets = new ConfigurationBuilder()
        .AddUserSecrets(typeof(Program).Assembly, optional: true)
        .Build();

    public static string Ffprobe() =>
        Environment.GetEnvironmentVariable("FFPROBE")
        ?? Existing(Secrets["LocalTools:FfprobePath"])
        ?? (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(dir => Path.Combine(dir, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe"))
            .FirstOrDefault(File.Exists)
        ?? throw new InvalidOperationException("Real-media tests need ffprobe: set FFPROBE, user secrets or PATH.");

    // FFmpeg sits next to ffprobe in every normal install.
    public static string Ffmpeg() =>
        Path.Combine(Path.GetDirectoryName(Ffprobe())!, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");

    public static string Whisper() =>
        Environment.GetEnvironmentVariable("WHISPER_CLI")
        ?? Existing(Secrets["LocalTools:WhisperCliPath"])
        ?? throw new InvalidOperationException("Transcription tests need whisper-cli: set WHISPER_CLI or LocalTools:WhisperCliPath in user secrets.");

    public static string WhisperModel() =>
        Environment.GetEnvironmentVariable("WHISPER_MODEL")
        ?? Existing(Secrets["LocalTools:WhisperModelPath"])
        ?? throw new InvalidOperationException("Transcription tests need a Whisper model: set WHISPER_MODEL or LocalTools:WhisperModelPath in user secrets.");

    static string? Existing(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
}
