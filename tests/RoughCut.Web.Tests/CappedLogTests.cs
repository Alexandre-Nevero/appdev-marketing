using System.Text;
using RoughCut.Web.Jobs;

namespace RoughCut.Web.Tests;

// FRD Q:jobs: retained logs at most 1 MiB per job.
public sealed class CappedLogTests
{
    [Fact]
    public void The_default_cap_is_1_MiB()
    {
        Assert.Equal(1_048_576, new CappedLog().MaxBytes);
    }

    [Fact]
    public void Lines_under_the_cap_are_kept_in_order()
    {
        var log = new CappedLog(maxBytes: 100);

        log.Append("first");
        log.Append("second");

        Assert.Equal("first\nsecond\n", log.ToString());
        Assert.False(log.Truncated);
    }

    [Fact]
    public void Output_past_the_cap_is_dropped_and_marked()
    {
        var log = new CappedLog(maxBytes: 20);

        log.Append("0123456789");   // 11 bytes with the newline
        log.Append("abcdefghij");   // would reach 22 bytes: dropped
        log.Append("more");         // dropped too, even though it is short

        Assert.True(log.Truncated);
        Assert.Equal("0123456789\n[log truncated at 20 bytes]\n", log.ToString());
    }

    [Fact]
    public void The_cap_counts_bytes_not_characters()
    {
        var log = new CappedLog(maxBytes: 10);

        log.Append("ééééé");   // 5 characters but 10 bytes in UTF-8, plus the newline: over the cap

        Assert.True(log.Truncated);
        Assert.True(Encoding.UTF8.GetByteCount(log.ToString()) < 60);
    }
}
