using RoughCut.Web.Media;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// F-006 render inputs derived only from the approved snapshot (FRD §6.1); never from client arguments.
public sealed class RenderPlanTests
{
    static PlanRange R(long start, long end) => new(start, end);

    [Fact]
    public void Each_kept_range_is_trimmed_from_matching_audio_and_video_then_concatenated()
    {
        var filter = RenderPlan.Filter([R(0, 1500), R(3500, 6000)]);

        Assert.Equal(
            "[0:v]trim=start=0.000:end=1.500,setpts=PTS-STARTPTS[v0];" +
            "[0:a]atrim=start=0.000:end=1.500,asetpts=PTS-STARTPTS[a0];" +
            "[0:v]trim=start=3.500:end=6.000,setpts=PTS-STARTPTS[v1];" +
            "[0:a]atrim=start=3.500:end=6.000,asetpts=PTS-STARTPTS[a1];" +
            "[v0][a0][v1][a1]concat=n=2:v=1:a=1[v][a]",
            filter);
    }

    [Fact]
    public void Millisecond_times_are_written_exactly_in_seconds()
    {
        Assert.Contains("trim=start=1.001:end=12.345,", RenderPlan.Filter([R(1001, 12345)]));
    }

    [Fact]
    public void The_source_map_follows_the_FRD_fixture()
    {
        // Keeping [0,1500) and [3500,6000): source 3500 is output 1500; 4000 ms in all.
        var map = RenderPlan.Map([R(0, 1500), R(3500, 6000)]);

        Assert.Equal([new MappedRange(0, 1500, 0, 1500), new MappedRange(3500, 6000, 1500, 4000)], map);
    }

    [Theory]
    [MemberData(nameof(BadGeometry))]
    public void Kept_ranges_that_are_not_positive_sorted_separate_and_in_bounds_are_refused(PlanRange[] kept)
    {
        Assert.False(RenderPlan.IsValid(6000, kept));
    }

    public static TheoryData<PlanRange[]> BadGeometry() => new()
    {
        Array.Empty<PlanRange>(),            // nothing to render
        new[] { R(1000, 1000) },             // empty
        new[] { R(2000, 1000) },             // reversed
        new[] { R(-1, 1000) },               // before the source
        new[] { R(5000, 6001) },             // past the end
        new[] { R(3000, 4000), R(0, 1000) }, // out of source order
        new[] { R(0, 2000), R(1500, 3000) }, // overlapping
    };

    [Fact]
    public void Valid_kept_ranges_are_accepted()
    {
        Assert.True(RenderPlan.IsValid(6000, [R(0, 1500), R(3500, 6000)]));
        Assert.True(RenderPlan.IsValid(6000, [R(0, 6000)]));
    }

    [Fact]
    public void A_saved_snapshot_reads_back_what_was_approved()
    {
        var canonical = PlanSnapshot.Canonical("ab12", 6000, 3, 2, [R(1500, 3500)], [R(0, 1500), R(3500, 6000)]);

        var facts = PlanSnapshot.Read(canonical);

        Assert.Equal("ab12", facts.SourceSha256);
        Assert.Equal(6000, facts.SourceMs);
        Assert.Equal(3, facts.TranscriptRevision);
        Assert.Equal(2, facts.PlanRevision);
        Assert.Equal([R(1500, 3500)], facts.Removed);
        Assert.Equal([R(0, 1500), R(3500, 6000)], facts.Kept);
    }

    [Fact]
    public void A_snapshot_without_a_transcript_reads_back_as_unavailable()
    {
        var facts = PlanSnapshot.Read(PlanSnapshot.Canonical("ab12", 6000, null, 0, [], [R(0, 6000)]));

        Assert.Null(facts.TranscriptRevision);
    }

    // Q:render and BR-006: the rendered file itself must match the plan, not just exit with 0.
    static ProbeReport Probe(long durationMs, params (string Type, string Codec)[] streams) =>
        new(1000, durationMs, [.. streams.Select(s => new ProbedStream(s.Type, s.Codec))]);

    [Theory]
    [InlineData(4000)]
    [InlineData(3966)]   // within one frame at 30 fps
    [InlineData(4034)]
    public void A_render_within_one_frame_of_the_plan_with_one_H264_and_one_AAC_stream_passes(long durationMs)
    {
        Assert.Empty(RenderCheck.Problems(Probe(durationMs, ("video", "h264"), ("audio", "aac")), 4000));
    }

    [Theory]
    [InlineData(3965)]
    [InlineData(4035)]
    [InlineData(6000)]   // the whole source: the cut was not applied
    public void A_render_of_the_wrong_length_fails(long durationMs)
    {
        Assert.NotEmpty(RenderCheck.Problems(Probe(durationMs, ("video", "h264"), ("audio", "aac")), 4000));
    }

    [Fact]
    public void A_render_with_missing_extra_or_other_streams_fails()
    {
        Assert.NotEmpty(RenderCheck.Problems(Probe(4000, ("video", "h264")), 4000));
        Assert.NotEmpty(RenderCheck.Problems(Probe(4000, ("video", "h264"), ("audio", "aac"), ("audio", "aac")), 4000));
        Assert.NotEmpty(RenderCheck.Problems(Probe(4000, ("video", "mpeg4"), ("audio", "aac")), 4000));
    }
}
