using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

// Installing FFmpeg is enough: FFmpeg and FFprobe that are not configured are found on PATH, in absolute folders
// only (FRD §5.3 trusted executable paths), and every part of the app uses what was found.
public sealed class ToolSearchTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("roughcut-path-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    static readonly bool Windows = OperatingSystem.IsWindows();

    static string Exe(string tool) => Windows ? tool + ".exe" : tool;

    string Folder(string name, params string[] tools)
    {
        var folder = Path.Combine(root, name);
        Directory.CreateDirectory(folder);
        foreach (var tool in tools) File.WriteAllText(Path.Combine(folder, Exe(tool)), "");
        return folder;
    }

    [Test]
    public void Finds_a_tool_in_the_first_absolute_folder_that_has_it()
    {
        // Arrange
        var empty = Folder("a-empty");
        var first = Folder("b-first", "ffmpeg");
        var second = Folder("c-second", "ffmpeg");

        // Act
        var search = new ToolSearch([empty, first, second], Windows);

        // Assert
        Assert.That(search.Find("ffmpeg"), Is.EqualTo(Path.Combine(first, Exe("ffmpeg"))));
        Assert.That(search.Find("ffprobe"), Is.Null);
    }

    [Test]
    public void Relative_current_and_empty_entries_are_never_searched()
    {
        // Arrange
        var folder = Folder("relative", "ffmpeg");
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, folder);
        Assume.That(Path.IsPathFullyQualified(relative), Is.False, "the temp folder is on another drive");

        // Act
        var search = new ToolSearch([relative, ".", "", "   "], Windows);

        // Assert
        Assert.That(search.Find("ffmpeg"), Is.Null);
    }

    [Test]
    public void Quoted_folders_are_searched_like_plain_ones()
    {
        // Act
        var folder = Folder("quoted", "ffprobe");

        // Assert
        Assert.That(new ToolSearch(["\"" + folder + "\""], Windows).Find("ffprobe"), Is.EqualTo(Path.Combine(folder, Exe("ffprobe"))));
    }

    [Test]
    public void A_configured_path_is_kept_even_when_its_file_is_missing()
    {
        // Arrange
        var folder = Folder("configured", "ffmpeg", "ffprobe");
        var missing = Path.Combine(root, "nowhere", Exe("ffmpeg"));
        var tools = new LocalToolsOptions { FfmpegPath = missing };

        // Act
        tools.FillFromPath(new ToolSearch([folder], Windows));

        // Assert
        // Setup reports the mistake instead of quietly running a different FFmpeg.
        Assert.That((tools.FfmpegPath, tools.FfmpegFromPath), Is.EqualTo((missing, false)));
        Assert.That((tools.FfprobePath, tools.FfprobeFromPath), Is.EqualTo((Path.Combine(folder, Exe("ffprobe")), true)));
    }

    [Test]
    public void The_whole_app_uses_the_tools_found_on_PATH()
    {
        // Arrange
        var folder = Folder("app", "ffmpeg", "ffprobe");
        using var app = new TestApp(services => services.AddSingleton(new ToolSearch([folder], Windows)));

        // Act
        // What Setup, import and every job read.
        var tools = app.Services.GetRequiredService<IOptions<LocalToolsOptions>>().Value;

        // Assert
        Assert.That((tools.FfmpegPath, tools.FfmpegFromPath), Is.EqualTo((Path.Combine(folder, Exe("ffmpeg")), true)));
        Assert.That((tools.FfprobePath, tools.FfprobeFromPath), Is.EqualTo((Path.Combine(folder, Exe("ffprobe")), true)));
    }
}
