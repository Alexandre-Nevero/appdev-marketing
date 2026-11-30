using RoughCut.Web.Plans;

namespace RoughCut.Web.Tests;

// FRD §6.1 timeline arithmetic on integer source milliseconds, half-open [start, end).
public sealed class PlanMathTests
{
    static PlanRange R(long start, long end) => new(start, end);

    [Fact]
    public void The_FRD_fixture_keeps_4000_ms()
    {
        var kept = PlanMath.Kept(6000, [R(1500, 3500)]);

        Assert.Equal([R(0, 1500), R(3500, 6000)], kept);
        Assert.Equal(4000, PlanMath.Total(kept));
    }

    [Fact]
    public void Overlapping_and_touching_removals_are_merged_not_summed()
    {
        var removed = PlanMath.Union([R(3000, 4000), R(1000, 2000), R(1500, 3000)]);

        Assert.Equal([R(1000, 4000)], removed);
    }

    [Fact]
    public void Separate_removals_stay_separate_and_in_source_order()
    {
        Assert.Equal([R(100, 200), R(500, 600)], PlanMath.Union([R(500, 600), R(100, 200)]));
    }

    [Fact]
    public void Restoring_the_middle_of_a_removal_splits_it()
    {
        var removed = PlanMath.Subtract([R(1000, 4000)], R(2000, 3000));

        Assert.Equal([R(1000, 2000), R(3000, 4000)], removed);
    }

    [Fact]
    public void Restoring_across_two_removals_trims_both()
    {
        var removed = PlanMath.Subtract([R(1000, 2000), R(3000, 4000)], R(1500, 3500));

        Assert.Equal([R(1000, 1500), R(3500, 4000)], removed);
    }

    [Fact]
    public void Nothing_removed_keeps_the_whole_source()
    {
        Assert.Equal([R(0, 6000)], PlanMath.Kept(6000, []));
    }

    [Fact]
    public void Removal_at_both_ends_keeps_only_the_middle()
    {
        Assert.Equal([R(1000, 5000)], PlanMath.Kept(6000, [R(0, 1000), R(5000, 6000)]));
    }
}
