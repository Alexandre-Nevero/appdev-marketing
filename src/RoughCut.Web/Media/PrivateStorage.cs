namespace RoughCut.Web.Media;

// Private on-disk storage (FRD §5.3, F-001). Never inside the public web root;
// file names are generated here, never taken from user input.
public sealed class PrivateStorage
{
    public PrivateStorage(string root, string contentRoot, string webRoot)
    {
        Root = Path.GetFullPath(root, contentRoot);   // resolves "App_Data" and "..", gives an absolute path
        if (IsInside(Root, Path.GetFullPath(webRoot)))
            throw new InvalidOperationException("Storage:Root must not be inside the public web root.");
    }

    public string Root { get; }

    public string Staging => Path.Combine(Root, "staging");

    public string NewStagingFile()
    {
        Directory.CreateDirectory(Staging);
        return Path.Combine(Staging, Guid.NewGuid().ToString("N"));
    }

    // Adding a trailing "\" stops "wwwroot-private" from matching "wwwroot".
    // Ignoring case on every OS: refusing a look-alike is safer than exposing files.
    static bool IsInside(string path, string folder)
    {
        var a = Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar;
        var b = Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
    }
}
