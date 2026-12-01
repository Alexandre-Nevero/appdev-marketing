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

    // ---- word confidence (PRD F-002 "uncertainty", BR-002: show uncertainty, never a safety percentage) ----

    // One timed segment with these tokens, shaped like whisper-cli -ojf output (text and p per token).
    static string Scored(params (string Text, double P)[] tokens) =>
        $$"""{ "result": { "language": "en" }, "transcription": [ { "offsets": { "from": 0, "to": 3000 }, "text": " Words.", "tokens": [ {{string.Join(", ", tokens.Select(t => $$"""{ "text": "{{t.Text}}", "p": {{t.P.ToString(System.Globalization.CultureInfo.InvariantCulture)}} }"""))}} ] } ] }""";

    static bool? LowConfidence(string json) => Assert.Single(WhisperTranscript.Parse(json, 13_100)!.Lines).LowConfidence;

    [Fact]
    public void A_word_heard_with_a_score_below_one_half_marks_its_line_low_confidence()
    {
        // From the real speech.mp4 run: " 1" in "Take 1" scored 0.496548.
        Assert.True(LowConfidence(Scored(("[_BEG_]", 0.97), (" Take", 0.9), (" 1", 0.496548), (".", 0.69))));
    }

    [Fact]
    public void Low_scores_on_punctuation_and_whisper_markers_do_not_mark_a_line()
    {
        // A word at exactly one half is not below it; "," and the [_TT_...] marker score low but are not words.
        Assert.False(LowConfidence(Scored(("[_BEG_]", 0.97), (" Hello", 0.5), (",", 0.1), (" there", 0.99), ("[_TT_150]", 0.036))));
    }

    [Fact]
    public void A_word_piece_with_a_low_score_marks_the_line()
    {
        // whisper splits some words: " recurs" + "ion". Either piece being unsure makes the line unsure.
        Assert.True(LowConfidence(Scored((" recurs", 0.98), ("ion", 0.2))));
    }

    [Theory]
    [InlineData("\"offsets\": { \"from\": 0, \"to\": 500 },")]                                                  // no tokens at all
    [InlineData("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \".\", \"p\": 0.9 } ],")]     // no word tokens
    [InlineData("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \" Hi\" } ],")]               // a word without a score
    [InlineData("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \" Hi\", \"p\": \"0.9\" } ],")] // a score that is not a number
    public void Without_word_scores_confidence_is_unknown_rather_than_assumed(string segment)
    {
        Assert.Null(LowConfidence(One(segment)));
    }

    [Fact]
    public void One_unscored_word_does_not_hide_another_word_that_scored_low()
    {
        Assert.True(LowConfidence(One("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \" Hi\" }, { \"text\": \" you\", \"p\": 0.1 } ],")));
    }

    [Fact]
    public void One_unscored_word_leaves_an_otherwise_confident_line_unknown()
    {
        // Confident means every word was scored at or above one half; a word with no score is not known to be fine.
        Assert.Null(LowConfidence(One("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \" Hi\" }, { \"text\": \" you\", \"p\": 0.9 } ],")));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{ \"result\": { \"language\": \"en\" } }")]
    public void Output_that_is_not_a_whisper_transcript_gives_nothing(string json)
    {
        Assert.Null(WhisperTranscript.Parse(json, 13_100));
    }
}
