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

}
