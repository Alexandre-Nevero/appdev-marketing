using System.Text;
using RoughCut.Web.Jobs;

namespace RoughCut.Web.Tests;

// FRD Q:jobs: retained logs at most 1 MiB per job.
public sealed class CappedLogTests
{
    [Test]
    public void The_default_cap_is_1_MiB()
    {
        Assert.That(new CappedLog().MaxBytes, Is.EqualTo(1_048_576));
    }

    [Test]
    public void Lines_under_the_cap_are_kept_in_order()
    {
        // Arrange
        var log = new CappedLog(maxBytes: 100);

        // Act
        log.Append("first");
        log.Append("second");

        // Assert
        Assert.That(log.ToString(), Is.EqualTo("first\nsecond\n"));
        Assert.That(log.Truncated, Is.False);
    }

    [Test]
    public void Output_past_the_cap_is_dropped_and_marked()
    {
        // Arrange
        var log = new CappedLog(maxBytes: 20);

        // Act
        log.Append("0123456789");   // 11 bytes with the newline
        log.Append("abcdefghij");   // would reach 22 bytes: dropped
        log.Append("more");         // dropped too, even though it is short

        // Assert
        Assert.That(log.Truncated, Is.True);
        Assert.That(log.ToString(), Is.EqualTo("0123456789\n[log truncated at 20 bytes]\n"));
    }

    [Test]
    public void The_cap_counts_bytes_not_characters()
    {
        // Arrange
        var log = new CappedLog(maxBytes: 10);

        // Act
        log.Append("ééééé");   // 5 characters but 10 bytes in UTF-8, plus the newline: over the cap

        // Assert
        Assert.That(log.Truncated, Is.True);
        Assert.That(Encoding.UTF8.GetByteCount(log.ToString()) < 60, Is.True);
    }
}
