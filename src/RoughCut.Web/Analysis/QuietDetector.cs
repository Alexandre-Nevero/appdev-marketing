namespace RoughCut.Web.Analysis;

// Q:detector settings. Values outside the permitted ranges are refused (ERR-001), never silently clamped.
public sealed record DetectorSettings(double ThresholdDbfs, long MinimumMs, long HandleMs)
{
    public static DetectorSettings Default { get; } = new(-40, 1500, 300);

    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (!double.IsFinite(ThresholdDbfs) || ThresholdDbfs < -60 || ThresholdDbfs > -20)
            problems.Add("Quiet threshold must be between -60 and -20 dBFS.");
        if (MinimumMs < 500 || MinimumMs > 5000)
            problems.Add("Minimum quiet length must be between 500 and 5000 ms.");
        if (HandleMs < 100 || HandleMs > 1000)
            problems.Add("Kept padding must be between 100 and 1000 ms per side.");
        return problems;
    }
}

// A measured low-volume run [MeasuredStart, MeasuredEnd) and the padded interior proposed for review.
public readonly record struct QuietSpan(long MeasuredStartMs, long MeasuredEndMs, long ProposedStartMs, long ProposedEndMs);

// F-003 low-volume analysis (FRD §6.1). Measures audio level in 10 ms windows; that is all it knows.
// A quiet word can be inside a proposal: every proposal stays pending until the owner decides.
public static class QuietDetector
{
    public const int WindowMs = 10;

    public static IReadOnlyList<QuietSpan> Find(ReadOnlySpan<short> samples, int sampleRate, long sourceMs, DetectorSettings settings)
    {
        var spans = new List<QuietSpan>();
        var perWindow = sampleRate * WindowMs / 1000;
        long? runStart = null;
        var windows = (samples.Length + perWindow - 1) / perWindow;

        for (var w = 0; w <= windows; w++)
        {
            var quiet = w < windows && Level(samples.Slice(w * perWindow, Math.Min(perWindow, samples.Length - w * perWindow)))
                < settings.ThresholdDbfs;
            var at = Math.Min((long)w * WindowMs, sourceMs);
            if (quiet && runStart is null) runStart = at;
            if (!quiet && runStart is { } start)
            {
                runStart = null;
                if (at - start < settings.MinimumMs) continue;
                var (from, to) = (start + settings.HandleMs, at - settings.HandleMs);
                if (to > from) spans.Add(new QuietSpan(start, at, from, to));   // skip empty interiors
            }
        }
        return spans;
    }

    // RMS level in dBFS; digital silence is negative infinity.
    static double Level(ReadOnlySpan<short> window)
    {
        double sum = 0;
        foreach (var sample in window) sum += (double)sample * sample;
        var rms = Math.Sqrt(sum / window.Length) / 32768.0;
        return rms == 0 ? double.NegativeInfinity : 20 * Math.Log10(rms);
    }
}
