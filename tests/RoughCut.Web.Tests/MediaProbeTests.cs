using Microsoft.Extensions.Options;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

// Real-media tests: the real ffprobe on the files in Fixtures/Media (FRD §7 TC-001).
// ffprobe comes from the FFPROBE environment variable, otherwise PATH. Tests only: the app never uses PATH.
[Category("RealMedia")]
public sealed class MediaProbeTests
{
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    static string FindFfprobe() =>
        Environment.GetEnvironmentVariable("FFPROBE")
        ?? (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(dir => Path.Combine(dir, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe"))
            .FirstOrDefault(File.Exists)
        ?? throw new InvalidOperationException("Real-media tests need ffprobe: set FFPROBE or put it on PATH.");

    static Task<ProbeReport?> Run(string file) =>
        new MediaProbe(Options.Create(new LocalToolsOptions { FfprobePath = FindFfprobe() }))
            .ProbeAsync(Path.Combine(Fixtures, file));

    [Test]
    public async Task The_valid_fixture_is_read_exactly()
    {
        // Act
        var report = await Run("valid.mp4");

        // Assert
        Assert.That(report, Is.Not.Null);
        Assert.That(report.Bytes, Is.EqualTo(80_962));
        Assert.That(report.DurationMs, Is.EqualTo(2_000));
        Assert.That(report.TimeBaseDen, Is.EqualTo(15_360));
        Assert.That(report.VideoFramePts.Count, Is.EqualTo(60));
        var video = Expect.Single(report.Streams, s => s.Type == "video");
        Assert.That((video.Codec, video.Width, video.Height, video.Rotation, video.StartPts), Is.EqualTo(("h264", 320, 180, 0, 0L)));
        Assert.That(Expect.Single(report.Streams, s => s.Type == "audio").Codec, Is.EqualTo("aac"));
    }

    [TestCase("valid.mp4")]
    [TestCase("render-6s.mp4")]
    public async Task Supported_fixtures_pass_the_format_check(string file)
    {
        // Act
        var result = MediaFormat.Check((await Run(file))!);

        // Assert
        Assert.That(result.Supported, Is.True, result.Rejection);
        Assert.That(result.Notes, Is.Empty);
    }

    [Test]
    public async Task The_subtitle_fixture_is_supported_with_a_note()
    {
        // Act
        var result = MediaFormat.Check((await Run("with-subtitles.mp4"))!);

        // Assert
        Assert.That(result.Supported, Is.True, result.Rejection);
        Assert.That(Expect.Single(result.Notes), Does.Contain("subtitle"));
    }

    [TestCase("video-mpeg4.mp4", "mpeg4")]
    [TestCase("audio-mp3.mp4", "mp3")]
    [TestCase("no-audio.mp4", "one audio stream")]
    [TestCase("two-audio-tracks.mp4", "one audio stream")]
    [TestCase("fps-25.mp4", "25 fps")]
    [TestCase("vfr.mp4", "Variable frame rate")]
    [TestCase("res-1440p.mp4", "1920x1080")]
    [TestCase("rotated-90.mp4", "rotated")]
    [TestCase("start-offset.mp4", "time zero")]
    [TestCase("over-10-minutes.mp4", "10 minutes")]
    public async Task Each_unsupported_fixture_is_rejected_for_its_own_reason(string file, string reason)
    {
        // Act
        var result = MediaFormat.Check((await Run(file))!);

        // Assert
        Assert.That(result.Supported, Is.False);
        Assert.That(result.Rejection, Does.Contain(reason));
    }

    [TestCase("not-media.mp4")]
    [TestCase("truncated.mp4")]
    public async Task Files_that_are_not_readable_media_give_no_report(string file)
    {
        Assert.That(await Run(file), Is.Null);
    }

    [TestCase(null)]
    [TestCase(@"C:\nowhere\ffprobe.exe")]
    public async Task A_missing_or_unset_ffprobe_is_reported_as_unavailable(string? path)
    {
        // Act
        var probe = new MediaProbe(Options.Create(new LocalToolsOptions { FfprobePath = path }));

        // Assert
        Assert.ThrowsAsync<ToolUnavailableException>(() => probe.ProbeAsync(Path.Combine(Fixtures, "valid.mp4")));
    }
}
