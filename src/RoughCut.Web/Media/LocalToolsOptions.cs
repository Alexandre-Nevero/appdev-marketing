namespace RoughCut.Web.Media;

public sealed class LocalToolsOptions
{
    public const string Section = "LocalTools";

    public string? FfmpegPath { get; set; }
    public string? FfprobePath { get; set; }
    public string? WhisperCliPath { get; set; }
    public string? WhisperModelPath { get; set; }
}
