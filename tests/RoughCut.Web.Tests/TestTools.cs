namespace RoughCut.Web.Tests;

// Shared by real-media tests. Tests only: the app itself never looks tools up on PATH.
static class TestTools
{
    public static string Ffprobe() =>
        Environment.GetEnvironmentVariable("FFPROBE")
        ?? (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(dir => Path.Combine(dir, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe"))
            .FirstOrDefault(File.Exists)
        ?? throw new InvalidOperationException("Real-media tests need ffprobe: set FFPROBE or put it on PATH.");


    // FFmpeg sits next to ffprobe in every normal install.
    public static string Ffmpeg() =>
        Path.Combine(Path.GetDirectoryName(Ffprobe())!, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");

}
