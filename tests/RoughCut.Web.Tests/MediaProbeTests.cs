using Microsoft.Extensions.Options;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

// Real-media tests: the real ffprobe on the files in Fixtures/Media (FRD §7 TC-001).
// ffprobe comes from the FFPROBE environment variable, otherwise PATH. Tests only: the app never uses PATH.
[Trait("Category", "RealMedia")]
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

    [Fact]
    public async Task The_valid_fixture_is_read_exactly()
    {
        var report = await Run("valid.mp4");

        Assert.NotNull(report);
        Assert.Equal(80_962, report.Bytes);
        Assert.Equal(2_000, report.DurationMs);
        Assert.Equal(15_360, report.TimeBaseDen);
        Assert.Equal(60, report.VideoFramePts.Count);
        var video = Assert.Single(report.Streams, s => s.Type == "video");
        Assert.Equal(("h264", 320, 180, 0, 0L), (video.Codec, video.Width, video.Height, video.Rotation, video.StartPts));
        Assert.Equal("aac", Assert.Single(report.Streams, s => s.Type == "audio").Codec);
    }

    [Theory]
    [InlineData("valid.mp4")]
    [InlineData("render-6s.mp4")]
    public async Task Supported_fixtures_pass_the_format_check(string file)
    {
        var result = MediaFormat.Check((await Run(file))!);

        Assert.True(result.Supported, result.Rejection);
        Assert.Empty(result.Notes);
    }

    [Fact]
    public async Task The_subtitle_fixture_is_supported_with_a_note()
    {
        var result = MediaFormat.Check((await Run("with-subtitles.mp4"))!);

        Assert.True(result.Supported, result.Rejection);
        Assert.Contains("subtitle", Assert.Single(result.Notes));
    }

    [Theory]
    [InlineData("video-mpeg4.mp4", "mpeg4")]
    [InlineData("audio-mp3.mp4", "mp3")]
    [InlineData("no-audio.mp4", "one audio stream")]
    [InlineData("two-audio-tracks.mp4", "one audio stream")]
    [InlineData("fps-25.mp4", "25 fps")]
    [InlineData("vfr.mp4", "Variable frame rate")]
    [InlineData("res-1440p.mp4", "1920x1080")]
    [InlineData("rotated-90.mp4", "rotated")]
    [InlineData("start-offset.mp4", "time zero")]
    [InlineData("over-10-minutes.mp4", "10 minutes")]
    public async Task Each_unsupported_fixture_is_rejected_for_its_own_reason(string file, string reason)
    {
        var result = MediaFormat.Check((await Run(file))!);

        Assert.False(result.Supported);
        Assert.Contains(reason, result.Rejection);
    }

    [Theory]
    [InlineData("not-media.mp4")]
    [InlineData("truncated.mp4")]
    public async Task Files_that_are_not_readable_media_give_no_report(string file)
    {
        Assert.Null(await Run(file));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"C:\nowhere\ffprobe.exe")]
    public async Task A_missing_or_unset_ffprobe_is_reported_as_unavailable(string? path)
    {
        var probe = new MediaProbe(Options.Create(new LocalToolsOptions { FfprobePath = path }));

        await Assert.ThrowsAsync<ToolUnavailableException>(() => probe.ProbeAsync(Path.Combine(Fixtures, "valid.mp4")));
    }
}
