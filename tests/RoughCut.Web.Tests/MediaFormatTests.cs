using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// FRD §5.2 Q:input. Each test starts from a supported file and breaks exactly one thing.
public sealed class MediaFormatTests
{
    // Matches what ffprobe reports for Fixtures/Media/valid.mp4.
    // Matches what ffprobe reports for Fixtures/Media/valid.mp4.
    static ProbeReport Valid() => new(Bytes: 80_962, DurationMs: 2_000,
    [
        new ProbedStream("video", "h264") { Width = 320, Height = 180 },
        new ProbedStream("audio", "aac"),
    ])
    {
        TimeBaseDen = 15_360,
        VideoFramePts = Frames(60, gap: 512),
        FormatName = "mov,mp4,m4a,3gp,3g2,mj2",
        MajorBrand = "isom",
        CompatibleBrands = "isomiso2avc1mp41",
    };

    // Audit 2026-12 (issue 13): "One MP4" is the container, not the file name.
    [TestCase("mov,mp4,m4a,3gp,3g2,mj2", "qt  ", "QuickTime")]
    [TestCase("mov,mp4,m4a,3gp,3g2,mj2", null, "not an MP4")]
    [TestCase("mov,mp4,m4a,3gp,3g2,mj2", "3gp4", "brand")]
    [TestCase("matroska,webm", null, "not an MP4")]
    [TestCase(null, null, "not an MP4")]
    public void A_container_that_is_not_MP4_is_refused(string? formatName, string? brand, string mentions) =>
        AssertRejected(Valid() with { FormatName = formatName, MajorBrand = brand, CompatibleBrands = brand }, mentions);

    [Test]
    public void QuickTime_is_refused_even_when_it_lists_MP4_brands_as_compatible() =>
        AssertRejected(Valid() with { MajorBrand = "qt  ", CompatibleBrands = "qt  isommp42" }, "QuickTime");

    [Test]
    public void A_camera_brand_compatible_with_MP4_is_accepted() =>
        Assert.That(MediaFormat.Check(Valid() with { MajorBrand = "XAVC", CompatibleBrands = "XAVCmp42iso2" }).Supported, Is.True);

    [TestCase("isom")]
    [TestCase("mp42")]
    [TestCase("mp41")]
    [TestCase("iso5")]
    [TestCase("M4V ")]
    public void An_MP4_brand_is_accepted(string brand) =>
        Assert.That(MediaFormat.Check(Valid() with { MajorBrand = brand }).Supported, Is.True);

    // count frames, evenly spaced: 0, gap, 2*gap, ...
    static long[] Frames(int count, long gap) => [.. Enumerable.Range(0, count).Select(i => i * gap)];

    static void AssertRejected(ProbeReport probe, string mentions)
    {
        // Act
        var result = MediaFormat.Check(probe);

        // Assert
        Assert.That(result.Supported, Is.False);
        Assert.That(result.Facts, Is.Null);
        Assert.That(result.Rejection, Does.StartWith("This recording is outside the supported format."));
        Assert.That(result.Rejection, Does.Contain(mentions));
    }

    [Test]
    public void A_supported_recording_is_accepted_and_described()
    {
        // Act
        var result = MediaFormat.Check(Valid());

        // Assert
        Assert.That(result.Supported, Is.True);
        Assert.That(result.Rejection, Is.Null);
        Assert.That(result.Facts, Is.EqualTo(new MediaFacts(TimeSpan.FromSeconds(2), "H.264", "AAC", 30, 320, 180)));
    }

    [TestCase("mpeg4")]
    [TestCase("hevc")]
    public void Video_that_is_not_H264_is_rejected(string codec)
    {
        AssertRejected(Valid() with { Streams = [new("video", codec), new("audio", "aac")] }, codec);
    }

    [Test]
    public void A_file_without_video_is_rejected()
    {
        AssertRejected(Valid() with { Streams = [new("audio", "aac")] }, "one video stream");
    }

    [Test]
    public void A_second_video_stream_is_rejected()
    {
        AssertRejected(Valid() with { Streams = [new("video", "h264"), new("video", "h264"), new("audio", "aac")] }, "one video stream");
    }

    [Test]
    public void Audio_that_is_not_AAC_is_rejected()
    {
        AssertRejected(Valid() with { Streams = [new("video", "h264"), new("audio", "mp3")] }, "mp3");
    }

    [TestCase(0)]
    [TestCase(2)]
    public void Anything_but_exactly_one_audio_stream_is_rejected(int audioStreams)
    {
        var streams = new List<ProbedStream> { new("video", "h264") };
        streams.AddRange(Enumerable.Repeat(new ProbedStream("audio", "aac"), audioStreams));

        AssertRejected(Valid() with { Streams = streams }, "one audio stream");
    }
    [Test]
    public void A_file_of_exactly_1_GiB_is_accepted()
    {
        Assert.That(MediaFormat.Check(Valid() with { Bytes = 1_073_741_824 }).Supported, Is.True);
    }

    [Test]
    public void A_file_one_byte_over_1_GiB_is_rejected()
    {
        AssertRejected(Valid() with { Bytes = 1_073_741_825 }, "1 GiB");
    }

    [Test]
    public void A_recording_of_exactly_10_minutes_is_accepted()
    {
        Assert.That(MediaFormat.Check(Valid() with { DurationMs = 600_000 }).Supported, Is.True);
    }

    [TestCase(600_001)]     // one millisecond over
    [TestCase(601_000)]     // Fixtures/Media/over-10-minutes.mp4
    public void A_recording_longer_than_10_minutes_is_rejected(long durationMs)
    {
        AssertRejected(Valid() with { DurationMs = durationMs }, "10 minutes");
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void A_recording_with_no_duration_is_rejected(long durationMs)
    {
        AssertRejected(Valid() with { DurationMs = durationMs }, "no usable duration");
    }
    [TestCase(1920, 1080)]   // landscape at the limit
    [TestCase(1080, 1920)]   // portrait at the limit
    [TestCase(1280, 720)]
    public void Pictures_up_to_1920_by_1080_in_either_orientation_are_accepted(int width, int height)
    {
        // Act
        var probe = Valid() with { Streams = [new("video", "h264") { Width = width, Height = height }, new("audio", "aac")] };

        // Assert
        Assert.That(MediaFormat.Check(probe).Supported, Is.True);
    }

    [TestCase(1921, 1080)]
    [TestCase(1920, 1081)]
    [TestCase(1081, 1920)]
    [TestCase(2560, 1440)]   // Fixtures/Media/res-1440p.mp4
    public void Larger_pictures_are_rejected(int width, int height)
    {
        var probe = Valid() with { Streams = [new("video", "h264") { Width = width, Height = height }, new("audio", "aac")] };

        AssertRejected(probe, "1920x1080");
    }

    [TestCase(90)]           // Fixtures/Media/rotated-90.mp4
    [TestCase(-90)]
    [TestCase(180)]
    public void Rotated_video_is_rejected(int degrees)
    {
        var probe = Valid() with { Streams = [new("video", "h264") { Width = 320, Height = 180, Rotation = degrees }, new("audio", "aac")] };

        AssertRejected(probe, "rotated");
    }

    [Test]
    public void Video_that_does_not_start_at_zero_is_rejected()
    {
        // Fixtures/Media/start-offset.mp4: video starts at 1 s = 15360 ticks of 1/15360.
        var probe = Valid() with { Streams = [new("video", "h264") { Width = 320, Height = 180, StartPts = 15_360 }, new("audio", "aac")] };

        AssertRejected(probe, "time zero");
    }

    [Test]
    public void Audio_that_does_not_start_at_zero_is_rejected()
    {
        var probe = Valid() with { Streams = [new("video", "h264") { Width = 320, Height = 180 }, new("audio", "aac") { StartPts = -1_024 }] };

        AssertRejected(probe, "time zero");
    }

    [Test]
    public void A_subtitle_stream_is_accepted_and_reported_as_not_kept()
    {
        // Arrange
        var probe = Valid() with { Streams = [.. Valid().Streams, new("subtitle", "mov_text")] };

        // Act
        var result = MediaFormat.Check(probe);

        // Assert
        Assert.That(result.Supported, Is.True);
        Assert.That(Expect.Single(result.Notes), Does.Contain("subtitle"));
    }

    [Test]
    public void A_plain_supported_file_has_no_notes()
    {
        Assert.That(MediaFormat.Check(Valid()).Notes, Is.Empty);
    }

    [Test]
    public void Any_other_extra_stream_is_rejected()
    {
        var probe = Valid() with { Streams = [.. Valid().Streams, new("data", "tmcd")] };

        AssertRejected(probe, "data stream");
    }
    [Test]
    public void Frames_listed_out_of_order_are_still_judged_by_their_times()
    {
        // Act
        // ffprobe lists frames in decoding order, which differs from display order when B-frames are used.
        var shuffled = Frames(60, gap: 512).Reverse().ToArray();

        // Assert
        Assert.That(MediaFormat.Check(Valid() with { VideoFramePts = shuffled }).Supported, Is.True);
    }

    [Test]
    public void Constant_25_fps_is_rejected()
    {
        // Fixtures/Media/fps-25.mp4: time base 1/12800, every gap 512 ticks.
        AssertRejected(Valid() with { TimeBaseDen = 12_800, VideoFramePts = Frames(50, gap: 512) }, "25 fps");
    }

    [Test]
    public void Constant_29_97_fps_is_rejected()
    {
        // Common NTSC timing: time base 1/30000, every gap 1001 ticks.
        AssertRejected(Valid() with { TimeBaseDen = 30_000, VideoFramePts = Frames(60, gap: 1_001) }, "29.97 fps");
    }

    [Test]
    public void Variable_frame_rate_is_rejected_even_when_it_starts_at_30_fps()
    {
        // Fixtures/Media/vfr.mp4: 30 frames 512 ticks apart, then 9 frames 1536 apart.
        long[] pts = [.. Frames(31, gap: 512), .. Enumerable.Range(1, 9).Select(i => 15_360L + i * 1_536)];

        AssertRejected(Valid() with { VideoFramePts = pts }, "Variable frame rate");
    }

    [Test]
    public void A_single_uneven_gap_is_enough_to_reject()
    {
        long[] pts = [.. Frames(30, gap: 512), 30 * 512 + 1, .. Enumerable.Range(31, 29).Select(i => i * 512L + 1)];

        AssertRejected(Valid() with { VideoFramePts = pts }, "Variable frame rate");
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Too_few_frames_to_judge_timing_is_rejected(int frames)
    {
        AssertRejected(Valid() with { VideoFramePts = Frames(frames, gap: 512) }, "frame timing");
    }


}
