namespace RoughCut.Web.Media;

// Trusted locations of the separately installed native tools and Whisper model (FRD §5.1, §5.3).
// Paths are per machine: set them in user secrets or environment variables, not in committed appsettings.
// An unset path means the tool is not configured; nothing is looked up on PATH.
public sealed class LocalToolsOptions
{
    public const string Section = "LocalTools";

    public string? FfmpegPath { get; set; }
    public string? FfprobePath { get; set; }
    public string? WhisperCliPath { get; set; }
    public string? WhisperModelPath { get; set; }
}
