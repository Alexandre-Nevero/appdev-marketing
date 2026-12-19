using RoughCut.Web.Plans;

namespace RoughCut.Web.Tests;

// FRD §6.1 timeline arithmetic on integer source milliseconds, half-open [start, end).
// Plain unit tests in Arrange-Act-Assert form: no database, no web host.
public sealed class PlanMathTests
{
    static PlanRange R(long start, long end) => new(start, end);

    [Test]
    public void The_FRD_fixture_keeps_4000_ms()
    {
        // Arrange: a 6 s recording with 1.5 s to 3.5 s removed
        const long duration = 6000;
        PlanRange[] removed = [R(1500, 3500)];

        // Act
        var kept = PlanMath.Kept(duration, removed);

        // Assert
        Assert.That(kept, Is.EqualTo([R(0, 1500), R(3500, 6000)]));
        Assert.That(PlanMath.Total(kept), Is.EqualTo(4000));
    }

    [Test]
    public void Overlapping_and_touching_removals_are_merged_not_summed()
    {
        // Arrange: three removals, out of order, two overlapping and one touching
        PlanRange[] removals = [R(3000, 4000), R(1000, 2000), R(1500, 3000)];

        // Act
        var removed = PlanMath.Union(removals);

        // Assert
        Assert.That(removed, Is.EqualTo([R(1000, 4000)]));
    }

    [Test]
    public void Separate_removals_stay_separate_and_in_source_order()
    {
        // Arrange
        PlanRange[] removals = [R(500, 600), R(100, 200)];

        // Act
        var removed = PlanMath.Union(removals);

        // Assert
        Assert.That(removed, Is.EqualTo([R(100, 200), R(500, 600)]));
    }

    [Test]
    public void Restoring_the_middle_of_a_removal_splits_it()
    {
        // Arrange
        PlanRange[] removed = [R(1000, 4000)];
        var restored = R(2000, 3000);

        // Act
        var result = PlanMath.Subtract(removed, restored);

        // Assert
        Assert.That(result, Is.EqualTo([R(1000, 2000), R(3000, 4000)]));
    }

    [Test]
    public void Restoring_across_two_removals_trims_both()
    {
        // Arrange
        PlanRange[] removed = [R(1000, 2000), R(3000, 4000)];
        var restored = R(1500, 3500);

        // Act
        var result = PlanMath.Subtract(removed, restored);

        // Assert
        Assert.That(result, Is.EqualTo([R(1000, 1500), R(3500, 4000)]));
    }

    [Test]
    public void Nothing_removed_keeps_the_whole_source()
    {
        // Arrange: edge case, an empty plan
        PlanRange[] removed = [];

        // Act
        var kept = PlanMath.Kept(6000, removed);

        // Assert
        Assert.That(kept, Is.EqualTo([R(0, 6000)]));
    }

    [Test]
    public void Removal_at_both_ends_keeps_only_the_middle()
    {
        // Arrange: edge case, removals touching the start and the end of the recording
        PlanRange[] removed = [R(0, 1000), R(5000, 6000)];

        // Act
        var kept = PlanMath.Kept(6000, removed);

        // Assert
        Assert.That(kept, Is.EqualTo([R(1000, 5000)]));
    }
}
