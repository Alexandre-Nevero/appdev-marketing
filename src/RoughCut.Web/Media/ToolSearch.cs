namespace RoughCut.Web.Media;

// Finds FFmpeg and FFprobe on PATH when LocalTools:FfmpegPath/FfprobePath are not configured, so installing FFmpeg
// (for example with winget) is enough. FRD §5.3 trusted executable paths: only absolute PATH folders are searched,
// never the current folder, a relative or an empty entry, and the full path found is what runs. On Windows the
// user and machine PATH are read as well as this process's own, so FFmpeg installed after the terminal was opened
// is still found the next time Cutlist starts.
public sealed class ToolSearch(IEnumerable<string> folders, bool windows)
{
    readonly string[] folders = [.. folders];

    // Searches nowhere: tests use it so a computer's own PATH never changes their outcome.
    public static readonly ToolSearch None = new([], OperatingSystem.IsWindows());

    public static ToolSearch FromEnvironment()
    {
        var paths = new List<string?> { Environment.GetEnvironmentVariable("PATH") };
        if (OperatingSystem.IsWindows())
        {
            paths.Add(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User));
            paths.Add(Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
        }
        return new(paths.OfType<string>().SelectMany(path => path.Split(Path.PathSeparator)), OperatingSystem.IsWindows());
    }

    // The full path of the first "<tool>" (Windows: "<tool>.exe") in an absolute PATH folder, or null.
    public string? Find(string tool)
    {
        var file = windows ? tool + ".exe" : tool;
        foreach (var entry in folders)
        {
            var folder = Environment.ExpandEnvironmentVariables(entry.Trim().Trim('"'));
            if (folder.Length == 0 || !Path.IsPathFullyQualified(folder)) continue;
            var candidate = Path.Combine(folder, file);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
