using System.Diagnostics;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

// FRD §5.3 and Q:jobs with a real tool: fixed path, no shell, capped log, and on cancel the whole
// process tree is stopped within 5 seconds and its exit is actually observed.
[Trait("Category", "RealMedia")]
public sealed class ToolProcessTests
{
    [Fact]
    public async Task A_finished_tool_returns_its_exit_code_and_its_output_goes_to_the_log()
    {
        var log = new CappedLog();

        var exit = await ToolProcess.RunAsync(TestTools.Ffmpeg(), ["-hide_banner", "-version"], log, CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("ffmpeg version", log.ToString());
    }

    [Fact]
    public async Task A_failing_tool_returns_its_non_zero_exit_code()
    {
        var exit = await ToolProcess.RunAsync(TestTools.Ffmpeg(), ["-no-such-option"], new CappedLog(), CancellationToken.None);

        Assert.NotEqual(0, exit);
    }

    [Fact]
    public async Task Cancelling_stops_a_never_ending_tool_within_five_seconds_and_it_really_exits()
    {
        int? pid = null;
        using var cancel = new CancellationTokenSource();
        // An endless test pattern encoded to nowhere: runs until stopped.
        var running = ToolProcess.RunAsync(TestTools.Ffmpeg(),
            ["-hide_banner", "-f", "lavfi", "-i", "testsrc2=rate=30", "-f", "null", "-"],
            new CappedLog(), cancel.Token, started: id => pid = id);
        await Task.Delay(1_000);
        Assert.NotNull(pid);

        var clock = Stopwatch.StartNew();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"took {clock.Elapsed}");
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(pid!.Value));   // the process is gone
    }

    [Fact]
    public async Task A_huge_amount_of_output_is_capped()
    {
        var log = new CappedLog(maxBytes: 2_000);

        await ToolProcess.RunAsync(TestTools.Ffmpeg(), ["-hide_banner", "-codecs"], log, CancellationToken.None);

        Assert.True(log.Truncated);
    }

    [Fact]
    public async Task A_missing_tool_is_reported_as_unavailable()
    {
        await Assert.ThrowsAsync<ToolUnavailableException>(() =>
            ToolProcess.RunAsync(@"C:\nowhere\ffmpeg.exe", ["-version"], new CappedLog(), CancellationToken.None));
    }
}
