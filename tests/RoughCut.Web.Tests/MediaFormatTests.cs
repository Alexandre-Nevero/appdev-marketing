using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// FRD §5.2 Q:input. Each test starts from a supported file and breaks exactly one thing.
public sealed class MediaFormatTests
{
    // Matches what ffprobe reports for Fixtures/Media/valid.mp4.
    static ProbeReport Valid() => new(Bytes: 80_962, DurationMs: 2_000,
    [
        new ProbedStream("video", "h264") { Width = 320, Height = 180 },
        new ProbedStream("audio", "aac"),
    ]);

    static void AssertRejected(ProbeReport probe, string mentions)
    {
        var result = MediaFormat.Check(probe);

        Assert.False(result.Supported);
        Assert.Null(result.Facts);
        Assert.StartsWith("This recording is outside the supported format.", result.Rejection);
        Assert.Contains(mentions, result.Rejection);
    }

    [Fact]
    public void A_supported_recording_is_accepted_and_described()
    {
        var result = MediaFormat.Check(Valid());

        Assert.True(result.Supported);
        Assert.Null(result.Rejection);
        Assert.Equal(new MediaFacts(TimeSpan.FromSeconds(2), "H.264", "AAC", 30, 320, 180), result.Facts);
    }

    [Theory]
    [InlineData("mpeg4")]
    [InlineData("hevc")]
    public void Video_that_is_not_H264_is_rejected(string codec)
    {
        AssertRejected(Valid() with { Streams = [new("video", codec), new("audio", "aac")] }, codec);
    }

    [Fact]
    public void A_file_without_video_is_rejected()
    {
        AssertRejected(Valid() with { Streams = [new("audio", "aac")] }, "one video stream");
    }

    [Fact]
    public void A_second_video_stream_is_rejected()
    {
        AssertRejected(Valid() with { Streams = [new("video", "h264"), new("video", "h264"), new("audio", "aac")] }, "one video stream");
    }

    [Fact]
    public void Audio_that_is_not_AAC_is_rejected()
    {
        AssertRejected(Valid() with { Streams = [new("video", "h264"), new("audio", "mp3")] }, "mp3");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Anything_but_exactly_one_audio_stream_is_rejected(int audioStreams)
    {
        var streams = new List<ProbedStream> { new("video", "h264") };
        streams.AddRange(Enumerable.Repeat(new ProbedStream("audio", "aac"), audioStreams));

        AssertRejected(Valid() with { Streams = streams }, "one audio stream");
    }
    [Fact]
    public void A_file_of_exactly_1_GiB_is_accepted()
    {
        Assert.True(MediaFormat.Check(Valid() with { Bytes = 1_073_741_824 }).Supported);
    }

    [Fact]
    public void A_file_one_byte_over_1_GiB_is_rejected()
    {
        AssertRejected(Valid() with { Bytes = 1_073_741_825 }, "1 GiB");
    }

    [Fact]
    public void A_recording_of_exactly_10_minutes_is_accepted()
    {
        Assert.True(MediaFormat.Check(Valid() with { DurationMs = 600_000 }).Supported);
    }

    [Theory]
    [InlineData(600_001)]     // one millisecond over
    [InlineData(601_000)]     // Fixtures/Media/over-10-minutes.mp4
    public void A_recording_longer_than_10_minutes_is_rejected(long durationMs)
    {
        AssertRejected(Valid() with { DurationMs = durationMs }, "10 minutes");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_recording_with_no_duration_is_rejected(long durationMs)
    {
        AssertRejected(Valid() with { DurationMs = durationMs }, "no usable duration");
    }

}
