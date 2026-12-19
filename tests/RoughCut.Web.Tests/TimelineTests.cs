using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

public sealed class TimelineTests
{
    [Test]
    public void Kept_ranges_match_the_FRD_hand_derived_fixture()
    {
        // Act
        var kept = Timeline.Kept(6000, [new TimeRange(1500, 3500)]);

        // Assert
        Assert.That(kept, Is.EqualTo([new TimeRange(0, 1500), new TimeRange(3500, 6000)]));
        Assert.That(kept.Sum(r => r.Length), Is.EqualTo(4000));
    }

    [Test]
    public void Overlapping_and_unsorted_removals_are_counted_once()
    {
        // Act
        var kept = Timeline.Kept(6000, [new TimeRange(4000, 5000), new TimeRange(1000, 3000), new TimeRange(2000, 4000)]);

        // Assert
        Assert.That(kept, Is.EqualTo([new TimeRange(0, 1000), new TimeRange(5000, 6000)]));
    }

    [Test]
    public void Removals_outside_the_source_or_backwards_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => Timeline.Kept(6000, [new TimeRange(5000, 6500)]));
        Assert.Throws<ArgumentException>(() => Timeline.Kept(6000, [new TimeRange(3000, 3000)]));
    }

    [TestCase(552000, "09:12.0")]
    [TestCase(48200, "00:48.2")]
    [TestCase(532500, "08:52.5")]
    [TestCase(59960, "01:00.0")]
    [TestCase(3723400, "1:02:03.4")]
    public void Format_shows_tenths_of_a_second(int ms, string expected) =>
        Assert.That(Timeline.Format(ms), Is.EqualTo(expected));

    [Test]
    public void Only_decided_removals_take_material_out()
    {
        Take one = new(1, new TimeRange(48200, 52900)), two = new(2, new TimeRange(52900, 60400));
        Suggestion usingTakeTwo = new(1, SuggestionKind.RepeatedTake, new TimeRange(48200, 60400), Decision.Removed, "Take 1 of 2")
        {
            Takes = [one, two],
            UsedTake = 2,
        };
        Suggestion pendingQuiet = new(2, SuggestionKind.QuietSection, new TimeRange(245200, 254200), Decision.Pending, "9.0 s below −40 dBFS");
        Suggestion keptQuiet = pendingQuiet with { Decision = Decision.Kept };
        Suggestion removedQuiet = pendingQuiet with { Decision = Decision.Removed };

        Assert.That(usingTakeTwo.RemovedRanges(), Is.EqualTo([one.Range]));
        Assert.That(pendingQuiet.RemovedRanges(), Is.Empty);
        Assert.That(keptQuiet.RemovedRanges(), Is.Empty);
        Assert.That(removedQuiet.RemovedRanges(), Is.EqualTo([new TimeRange(245200, 254200)]));
    }
}
