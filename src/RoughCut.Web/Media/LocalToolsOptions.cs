namespace RoughCut.Web.Media;

public sealed class LocalToolsOptions
{
    public const string Section = "LocalTools";

    public string? FfmpegPath { get; set; }
    public string? FfprobePath { get; set; }
    public string? WhisperCliPath { get; set; }
    public string? WhisperModelPath { get; set; }

    // SHA-256 of the expected model file (FRD §5.1: record the exact artifact and checksum).
    public string? WhisperModelSha256 { get; set; }

    // True when the path was not configured and was found on PATH instead (FillFromPath); the Setup page says so.
    public bool FfmpegFromPath { get; set; }
    public bool FfprobeFromPath { get; set; }

    // Fills in FFmpeg and FFprobe from PATH where they are not configured. A configured path is kept even when its
    // file is missing, so Setup reports the mistake instead of quietly running a different FFmpeg.
    public void FillFromPath(ToolSearch search)
    {
        if (string.IsNullOrWhiteSpace(FfmpegPath) && search.Find("ffmpeg") is { } ffmpeg)
            (FfmpegPath, FfmpegFromPath) = (ffmpeg, true);
        if (string.IsNullOrWhiteSpace(FfprobePath) && search.Find("ffprobe") is { } ffprobe)
            (FfprobePath, FfprobeFromPath) = (ffprobe, true);
    }
}
