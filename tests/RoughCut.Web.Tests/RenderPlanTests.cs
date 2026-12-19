using System.Text.RegularExpressions;
using RoughCut.Web.Media;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// F-006 render inputs derived only from the approved snapshot (FRD §6.1); never from client arguments.
public sealed class RenderPlanTests
{
    static PlanRange R(long start, long end) => new(start, end);

    [Test]
    public void Each_kept_range_is_trimmed_from_matching_audio_and_video_then_concatenated()
    {
        // Act
        var filter = RenderPlan.Filter([R(0, 1500), R(3500, 6000)]);

        // Assert
        Assert.That(filter, Is.EqualTo("[0:v]trim=start_frame=0:end_frame=45,setpts=PTS-STARTPTS[v0];" +
            "[0:a]atrim=start=0.000000:end=1.500000,asetpts=PTS-STARTPTS[a0];" +
            "[0:v]trim=start_frame=105:end_frame=180,setpts=PTS-STARTPTS[v1];" +
            "[0:a]atrim=start=3.500000:end=6.000000,asetpts=PTS-STARTPTS[a1];" +
            "[v0][a0][v1][a1]concat=n=2:v=1:a=1[v][a]"));
    }

    [Test]
    public void Audio_and_video_are_cut_at_the_same_nearest_frame()
    {
        // Act
        var filter = RenderPlan.Filter([R(1001, 12345)]);

        // Assert
        Assert.That(filter, Does.Contain("[0:v]trim=start_frame=30:end_frame=370,"));
        Assert.That(filter, Does.Contain("[0:a]atrim=start=1.000000:end=12.333333,"));
    }

    // Each of these ranges is a little longer than a whole number of frames. Rounding every range up by itself made the
    // render longer than the plan with every cut, until RenderCheck refused it.
    [Test]
    public void Many_cuts_do_not_add_up_to_a_longer_render()
    {
        // Arrange
        var kept = Enumerable.Range(0, 40).Select(i => R(i * 2000, i * 2000 + 1005)).ToArray();

        // Act
        var frames = Regex.Matches(RenderPlan.Filter(kept), @"start_frame=(\d+):end_frame=(\d+)")
            .Sum(m => long.Parse(m.Groups[2].Value) - long.Parse(m.Groups[1].Value));

        // Assert
        Assert.That(frames * 1000 / 30.0, Is.EqualTo(40 * 1005).Within(RenderCheck.FrameMs));
    }

    [Test]
    public void The_source_map_follows_the_FRD_fixture()
    {
        // Act
        // Keeping [0,1500) and [3500,6000): source 3500 is output 1500; 4000 ms in all.
        var map = RenderPlan.Map([R(0, 1500), R(3500, 6000)]);

        // Assert
        Assert.That(map, Is.EqualTo([new MappedRange(0, 1500, 0, 1500), new MappedRange(3500, 6000, 1500, 4000)]));
    }

    [TestCaseSource(nameof(BadGeometry))]
    public void Kept_ranges_that_are_not_positive_sorted_separate_and_in_bounds_are_refused(PlanRange[] kept)
    {
        Assert.That(RenderPlan.IsValid(6000, kept), Is.False);
    }

    public static IEnumerable<TestCaseData> BadGeometry() =>
    [
        new(new object[] { Array.Empty<PlanRange>() }) { TestName = "Nothing to render" },
        new(new object[] { new[] { R(1000, 1000) } }) { TestName = "Empty" },
        new(new object[] { new[] { R(2000, 1000) } }) { TestName = "Reversed" },
        new(new object[] { new[] { R(-1, 1000) } }) { TestName = "Before the source" },
        new(new object[] { new[] { R(5000, 6001) } }) { TestName = "Past the end" },
        new(new object[] { new[] { R(3000, 4000), R(0, 1000) } }) { TestName = "Out of source order" },
        new(new object[] { new[] { R(0, 2000), R(1500, 3000) } }) { TestName = "Overlapping" },
    ];

    [Test]
    public void Valid_kept_ranges_are_accepted()
    {
        Assert.That(RenderPlan.IsValid(6000, [R(0, 1500), R(3500, 6000)]), Is.True);
        Assert.That(RenderPlan.IsValid(6000, [R(0, 6000)]), Is.True);
    }

    [Test]
    public void A_saved_snapshot_reads_back_what_was_approved()
    {
        // Arrange
        var canonical = PlanSnapshot.Canonical("ab12", 6000, 3, 2, [R(1500, 3500)], [R(0, 1500), R(3500, 6000)]);

        // Act
        var facts = PlanSnapshot.Read(canonical);

        // Assert
        Assert.That(facts.SourceSha256, Is.EqualTo("ab12"));
        Assert.That(facts.SourceMs, Is.EqualTo(6000));
        Assert.That(facts.TranscriptRevision, Is.EqualTo(3));
        Assert.That(facts.PlanRevision, Is.EqualTo(2));
        Assert.That(facts.Removed, Is.EqualTo([R(1500, 3500)]));
        Assert.That(facts.Kept, Is.EqualTo([R(0, 1500), R(3500, 6000)]));
    }

    [Test]
    public void A_snapshot_without_a_transcript_reads_back_as_unavailable()
    {
        // Act
        var facts = PlanSnapshot.Read(PlanSnapshot.Canonical("ab12", 6000, null, 0, [], [R(0, 6000)]));

        // Assert
        Assert.That(facts.TranscriptRevision, Is.Null);
    }

    // Q:render and BR-006: the rendered file itself must match the plan, not just exit with 0.
    static ProbeReport Probe(long durationMs, params (string Type, string Codec)[] streams) =>
        new(1000, durationMs, [.. streams.Select(s => new ProbedStream(s.Type, s.Codec))]);

    [TestCase(4000)]
    [TestCase(3966)]   // within one frame at 30 fps
    [TestCase(4034)]
    public void A_render_within_one_frame_of_the_plan_with_one_H264_and_one_AAC_stream_passes(long durationMs)
    {
        Assert.That(RenderCheck.Problems(Probe(durationMs, ("video", "h264"), ("audio", "aac")), 4000), Is.Empty);
    }

    [TestCase(3965)]
    [TestCase(4035)]
    [TestCase(6000)]   // the whole source: the cut was not applied
    public void A_render_of_the_wrong_length_fails(long durationMs)
    {
        Assert.That(RenderCheck.Problems(Probe(durationMs, ("video", "h264"), ("audio", "aac")), 4000), Is.Not.Empty);
    }

    [Test]
    public void A_render_with_missing_extra_or_other_streams_fails()
    {
        Assert.That(RenderCheck.Problems(Probe(4000, ("video", "h264")), 4000), Is.Not.Empty);
        Assert.That(RenderCheck.Problems(Probe(4000, ("video", "h264"), ("audio", "aac"), ("audio", "aac")), 4000), Is.Not.Empty);
        Assert.That(RenderCheck.Problems(Probe(4000, ("video", "mpeg4"), ("audio", "aac")), 4000), Is.Not.Empty);
    }
}
