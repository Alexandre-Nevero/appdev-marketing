using System.Diagnostics;
using Microsoft.Extensions.Options;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

// 2026-12 backend audit, media intake: ffprobe output over the cap (issue 12) and the MP4 container itself
// (issue 13). Real ffprobe on the synthetic fixtures in Fixtures/Media.
[Category("RealMedia")]
public sealed class ProbeAuditTests
{
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    // over-10-minutes.mp4 lists about 18 000 video packets: far more output than the pipe holds. Once the cap is
    // passed the rest must still be read and dropped, or ffprobe blocks on a full pipe until the time limit.
    [Test]
    public async Task Output_over_the_cap_is_refused_promptly_instead_of_stalling_ffprobe()
    {
        // Arrange
        var probe = new MediaProbe(Options.Create(new LocalToolsOptions { FfprobePath = TestTools.Ffprobe() }))
        {
            MaxOutputChars = 1024,
            Timeout = TimeSpan.FromSeconds(30),
        };
        var clock = Stopwatch.StartNew();

        // Act
        var report = await probe.ProbeAsync(Path.Combine(Fixtures, "over-10-minutes.mp4"));

        // Assert
        Assert.That(report, Is.Null);
        Assert.That(clock.Elapsed < TimeSpan.FromSeconds(20), Is.True, $"took {clock.Elapsed}");
    }

    [TestCase("quicktime.mp4", "QuickTime")]     // same streams, written as a .mov (brand 'qt  ')
    [TestCase("matroska.mp4", "not an MP4")]     // same streams, written as Matroska
    public async Task Another_container_named_mp4_is_refused(string file, string mentions)
    {
        // Arrange
        var report = await new MediaProbe(Options.Create(new LocalToolsOptions { FfprobePath = TestTools.Ffprobe() }))
            .ProbeAsync(Path.Combine(Fixtures, file));

        // Act
        var check = MediaFormat.Check(Expect.Type<ProbeReport>(report));

        // Assert
        Assert.That(check.Supported, Is.False);
        Assert.That(check.Rejection, Does.Contain(mentions));
    }

    [TestCase("valid.mp4")]   // brand isom
    [TestCase("mp42.mp4")]    // brand mp42
    public async Task A_real_MP4_is_accepted(string file)
    {
        // Act
        var report = await new MediaProbe(Options.Create(new LocalToolsOptions { FfprobePath = TestTools.Ffprobe() }))
            .ProbeAsync(Path.Combine(Fixtures, file));

        // Assert
        Assert.That(MediaFormat.Check(Expect.Type<ProbeReport>(report)).Supported, Is.True);
    }
}
