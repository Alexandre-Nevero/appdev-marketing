using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// FRD F-002: whisper.cpp segment times become source milliseconds; bad times are marked unavailable,
// never turned into zero; empty output is not a transcript.
public sealed class WhisperTranscriptTests
{
    // The shape whisper-cli -oj wrote for Fixtures/Media/speech.mp4.
    const string Real = """
        {
          "result": { "language": "en" },
          "transcription": [
            { "offsets": { "from": 0, "to": 3000 }, "text": " Hello, this is Take 1." },
            { "offsets": { "from": 3000, "to": 6000 }, "text": " Today we learn about recursion." },
            { "offsets": { "from": 6000, "to": 8000 }, "text": " Hello, this is Take 2." },
            { "offsets": { "from": 8000, "to": 12000 }, "text": " Today we learn about recursion, step by step." }
          ]
        }
        """;

    static string One(string offsets, string text = " Words.") =>
        $$"""{ "result": { "language": "en" }, "transcription": [ { {{offsets}} "text": "{{text}}" } ] }""";

    [Fact]
    public void Segment_offsets_become_source_milliseconds_with_trimmed_text()
    {
        var parsed = WhisperTranscript.Parse(Real, sourceDurationMs: 13_100)!;

        Assert.Equal("en", parsed.Language);
        Assert.Equal(
            [
                (0L, 3_000L, "Hello, this is Take 1."),
                (3_000L, 6_000L, "Today we learn about recursion."),
                (6_000L, 8_000L, "Hello, this is Take 2."),
                (8_000L, 12_000L, "Today we learn about recursion, step by step."),
            ],
            parsed.Lines.Select(l => (l.StartMs!.Value, l.EndMs!.Value, l.Text)));
        Assert.All(parsed.Lines, l => Assert.True(l.Available));
    }

    [Theory]
    [InlineData("\"offsets\": { \"from\": -10, \"to\": 500 },")]      // negative
    [InlineData("\"offsets\": { \"from\": 900, \"to\": 500 },")]      // reversed
    [InlineData("\"offsets\": { \"from\": 500, \"to\": 500 },")]      // empty range
    [InlineData("\"offsets\": { \"from\": 0, \"to\": 13101 },")]      // past the end of the source
    [InlineData("\"offsets\": { \"from\": \"0\", \"to\": \"500\" },")] // not numbers
    [InlineData("")]                                                    // missing
    public void Bad_times_mark_the_segment_unavailable_instead_of_becoming_zero(string offsets)
    {
        var line = Assert.Single(WhisperTranscript.Parse(One(offsets), sourceDurationMs: 13_100)!.Lines);

        Assert.False(line.Available);
        Assert.Null(line.StartMs);
        Assert.Null(line.EndMs);
        Assert.Equal("Words.", line.Text);   // the words are kept for manual review
    }

    [Fact]
    public void A_segment_ending_exactly_at_the_end_of_the_source_is_fine()
    {
        var line = Assert.Single(WhisperTranscript.Parse(One("\"offsets\": { \"from\": 12000, \"to\": 13100 },"), 13_100)!.Lines);

        Assert.True(line.Available);
    }

    [Fact]
    public void Blank_segments_are_dropped()
    {
        var parsed = WhisperTranscript.Parse(One("\"offsets\": { \"from\": 0, \"to\": 500 },", text: "   "), 13_100)!;

        Assert.Empty(parsed.Lines);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{ \"result\": { \"language\": \"en\" } }")]
    public void Output_that_is_not_a_whisper_transcript_gives_nothing(string json)
    {
        Assert.Null(WhisperTranscript.Parse(json, 13_100));
    }
}
