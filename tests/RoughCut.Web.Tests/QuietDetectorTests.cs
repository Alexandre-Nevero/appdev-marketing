using RoughCut.Web.Analysis;

namespace RoughCut.Web.Tests;

// F-003 low-volume analysis (FRD §6.1, Q:detector). Hand-built signals at 16 kHz with known quiet spans.
public sealed class QuietDetectorTests
{
    const int Rate = 16_000;

    // Loud: a full-scale-ish square wave (about -6 dBFS). Quiet: digital silence.
    static short[] Signal(params (long Ms, bool Loud)[] parts)
    {
        var samples = new List<short>();
        foreach (var (ms, loud) in parts)
            for (var i = 0; i < ms * Rate / 1000; i++)
                samples.Add(loud ? (short)(i % 40 < 20 ? 16_000 : -16_000) : (short)0);
        return [.. samples];
    }

    static long Ms(short[] samples) => samples.Length * 1000L / Rate;

    [Fact]
    public void A_long_quiet_run_is_proposed_without_its_handles()
    {
        var samples = Signal((1000, true), (3000, false), (2000, true));

        var span = Assert.Single(QuietDetector.Find(samples, Rate, Ms(samples), DetectorSettings.Default));

        Assert.Equal(new QuietSpan(1000, 4000, 1300, 3700), span);
    }

    [Fact]
    public void A_run_shorter_than_the_minimum_is_not_proposed()
    {
        var samples = Signal((1000, true), (1490, false), (1000, true));

        Assert.Empty(QuietDetector.Find(samples, Rate, Ms(samples), DetectorSettings.Default));
    }

    [Fact]
    public void A_run_of_exactly_the_minimum_is_proposed()
    {
        var samples = Signal((1000, true), (1500, false), (1000, true));

        Assert.Equal([new QuietSpan(1000, 2500, 1300, 2200)], QuietDetector.Find(samples, Rate, Ms(samples), DetectorSettings.Default));
    }

    [Fact]
    public void Quiet_at_the_start_and_end_stays_inside_the_source()
    {
        var samples = Signal((2000, false), (1000, true), (2000, false));

        Assert.Equal([new QuietSpan(0, 2000, 300, 1700), new QuietSpan(3000, 5000, 3300, 4700)],
            QuietDetector.Find(samples, Rate, Ms(samples), DetectorSettings.Default));
    }

    [Fact]
    public void A_run_whose_handles_leave_nothing_is_skipped()
    {
        var samples = Signal((1000, true), (600, false), (1000, true));
        var settings = new DetectorSettings(-40, 500, 300);   // 600 - 2 x 300 = 0: no interior

        Assert.Empty(QuietDetector.Find(samples, Rate, Ms(samples), settings));
    }

    [Fact]
    public void The_threshold_decides_what_counts_as_quiet()
    {
        // A steady tone at about -36 dBFS (amplitude 520): quiet for a -30 threshold, loud for -40.
        var tone = Enumerable.Range(0, 3 * Rate).Select(i => (short)(i % 40 < 20 ? 520 : -520)).ToArray();

        Assert.Empty(QuietDetector.Find(tone, Rate, 3000, DetectorSettings.Default));
        Assert.Single(QuietDetector.Find(tone, Rate, 3000, new DetectorSettings(-30, 1500, 300)));
    }

    // ---- settings (Q:detector): finite, in range, never silently clamped ----------------------

    [Fact]
    public void The_defaults_are_the_FRD_defaults_and_valid()
    {
        Assert.Equal(new DetectorSettings(-40, 1500, 300), DetectorSettings.Default);
        Assert.Empty(DetectorSettings.Default.Problems());
    }

    [Theory]
    [InlineData(-60, 500, 100)]
    [InlineData(-20, 5000, 1000)]
    public void Settings_at_the_limits_are_valid(double threshold, long minimum, long handle)
    {
        Assert.Empty(new DetectorSettings(threshold, minimum, handle).Problems());
    }

    [Theory]
    [InlineData(-60.1, 1500, 300)]
    [InlineData(-19.9, 1500, 300)]
    [InlineData(double.NaN, 1500, 300)]
    [InlineData(double.NegativeInfinity, 1500, 300)]
    [InlineData(-40, 499, 300)]
    [InlineData(-40, 5001, 300)]
    [InlineData(-40, 1500, 99)]
    [InlineData(-40, 1500, 1001)]
    public void Settings_outside_the_limits_are_refused(double threshold, long minimum, long handle)
    {
        Assert.NotEmpty(new DetectorSettings(threshold, minimum, handle).Problems());
    }
}
