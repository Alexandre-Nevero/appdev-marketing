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

    [Test]
    public void Segment_offsets_become_source_milliseconds_with_trimmed_text()
    {
        // Act
        var parsed = WhisperTranscript.Parse(Real, sourceDurationMs: 13_100)!;

        // Assert
        Assert.That(parsed.Language, Is.EqualTo("en"));
        Assert.That(parsed.Lines.Select(l => (l.StartMs!.Value, l.EndMs!.Value, l.Text)), Is.EqualTo([
                (0L, 3_000L, "Hello, this is Take 1."),
                (3_000L, 6_000L, "Today we learn about recursion."),
                (6_000L, 8_000L, "Hello, this is Take 2."),
                (8_000L, 12_000L, "Today we learn about recursion, step by step."),
            ]));
        Expect.Each(parsed.Lines, l => Assert.That(l.Available, Is.True));
    }

    [TestCase("\"offsets\": { \"from\": -10, \"to\": 500 },")]      // negative
    [TestCase("\"offsets\": { \"from\": 900, \"to\": 500 },")]      // reversed
    [TestCase("\"offsets\": { \"from\": 500, \"to\": 500 },")]      // empty range
    [TestCase("\"offsets\": { \"from\": 0, \"to\": 13101 },")]      // past the end of the source
    [TestCase("\"offsets\": { \"from\": \"0\", \"to\": \"500\" },")] // not numbers
    [TestCase("")]                                                    // missing
    public void Bad_times_mark_the_segment_unavailable_instead_of_becoming_zero(string offsets)
    {
        // Act
        var line = Expect.Single(WhisperTranscript.Parse(One(offsets), sourceDurationMs: 13_100)!.Lines);

        // Assert
        Assert.That(line.Available, Is.False);
        Assert.That(line.StartMs, Is.Null);
        Assert.That(line.EndMs, Is.Null);
        Assert.That(line.Text, Is.EqualTo("Words."));   // the words are kept for manual review
    }

    [Test]
    public void A_segment_ending_exactly_at_the_end_of_the_source_is_fine()
    {
        // Act
        var line = Expect.Single(WhisperTranscript.Parse(One("\"offsets\": { \"from\": 12000, \"to\": 13100 },"), 13_100)!.Lines);

        // Assert
        Assert.That(line.Available, Is.True);
    }

    [Test]
    public void Blank_segments_are_dropped()
    {
        // Act
        var parsed = WhisperTranscript.Parse(One("\"offsets\": { \"from\": 0, \"to\": 500 },", text: "   "), 13_100)!;

        // Assert
        Assert.That(parsed.Lines, Is.Empty);
    }

    // ---- word confidence (PRD F-002 "uncertainty", BR-002: show uncertainty, never a safety percentage) ----

    // One timed segment with these tokens, shaped like whisper-cli -ojf output (text and p per token).
    static string Scored(params (string Text, double P)[] tokens) =>
        $$"""{ "result": { "language": "en" }, "transcription": [ { "offsets": { "from": 0, "to": 3000 }, "text": " Words.", "tokens": [ {{string.Join(", ", tokens.Select(t => $$"""{ "text": "{{t.Text}}", "p": {{t.P.ToString(System.Globalization.CultureInfo.InvariantCulture)}} }"""))}} ] } ] }""";

    static bool? LowConfidence(string json) => Expect.Single(WhisperTranscript.Parse(json, 13_100)!.Lines).LowConfidence;

    [Test]
    public void A_word_heard_with_a_score_below_one_half_marks_its_line_low_confidence()
    {
        // From the real speech.mp4 run: " 1" in "Take 1" scored 0.496548.
        Assert.That(LowConfidence(Scored(("[_BEG_]", 0.97), (" Take", 0.9), (" 1", 0.496548), (".", 0.69))), Is.True);
    }

    [Test]
    public void Low_scores_on_punctuation_and_whisper_markers_do_not_mark_a_line()
    {
        // A word at exactly one half is not below it; "," and the [_TT_...] marker score low but are not words.
        Assert.That(LowConfidence(Scored(("[_BEG_]", 0.97), (" Hello", 0.5), (",", 0.1), (" there", 0.99), ("[_TT_150]", 0.036))), Is.False);
    }

    [Test]
    public void A_word_piece_with_a_low_score_marks_the_line()
    {
        // whisper splits some words: " recurs" + "ion". Either piece being unsure makes the line unsure.
        Assert.That(LowConfidence(Scored((" recurs", 0.98), ("ion", 0.2))), Is.True);
    }

    [TestCase("\"offsets\": { \"from\": 0, \"to\": 500 },")]                                                  // no tokens at all
    [TestCase("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \".\", \"p\": 0.9 } ],")]     // no word tokens
    [TestCase("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \" Hi\" } ],")]               // a word without a score
    [TestCase("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \" Hi\", \"p\": \"0.9\" } ],")] // a score that is not a number
    public void Without_word_scores_confidence_is_unknown_rather_than_assumed(string segment)
    {
        Assert.That(LowConfidence(One(segment)), Is.Null);
    }

    [Test]
    public void One_unscored_word_does_not_hide_another_word_that_scored_low()
    {
        Assert.That(LowConfidence(One("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \" Hi\" }, { \"text\": \" you\", \"p\": 0.1 } ],")), Is.True);
    }

    [Test]
    public void One_unscored_word_leaves_an_otherwise_confident_line_unknown()
    {
        // Confident means every word was scored at or above one half; a word with no score is not known to be fine.
        Assert.That(LowConfidence(One("\"offsets\": { \"from\": 0, \"to\": 500 }, \"tokens\": [ { \"text\": \" Hi\" }, { \"text\": \" you\", \"p\": 0.9 } ],")), Is.Null);
    }

    // Whisper splits words into pieces: a piece without a leading space continues the word before it.
    const string Tokens = """
        "offsets": { "from": 0, "to": 2000 }, "tokens": [
          { "text": "[_BEG_]", "offsets": { "from": 0, "to": 0 } },
          { "text": " Artem", "offsets": { "from": 0, "to": 660 } },
          { "text": "is", "offsets": { "from": 660, "to": 920 } },
          { "text": " II", "offsets": { "from": 920, "to": 1180 } },
          { "text": ",", "offsets": { "from": 1180, "to": 1200 } },
          { "text": " flies", "offsets": { "from": 1300, "to": 1900 } },
          { "text": "[_TT_100]", "offsets": { "from": 2000, "to": 2000 } }
        ],
        """;

    [Test]
    public void Word_pieces_become_whole_words_with_their_approximate_times()
    {
        // Act
        var line = Expect.Single(WhisperTranscript.Parse(One(Tokens, " Artemis II, flies"), 13_100)!.Lines);

        // Assert
        // The comma stays with "II" but does not stretch its time into the pause after it.
        Assert.That(line.Words!.Select(w => (w.Text, w.StartMs, w.EndMs)), Is.EqualTo([
                ("Artemis", 0L, 920L),
                ("II,", 920L, 1_180L),
                ("flies", 1_300L, 1_900L),
            ]));
    }

    [TestCase("\"to\": 1900 } },", "\"to\": 99999 } },")]                                       // after the recording ends
    [TestCase("{ \"text\": \" flies\", \"offsets\": { \"from\": 1300,", "{ \"text\": \" flies\", \"offsets\": { \"from\": 100,")]   // out of order
    [TestCase("{ \"text\": \" flies\", \"offsets\": { \"from\": 1300, \"to\": 1900 } },", "{ \"text\": \" flies\" },")]          // missing
    public void Words_with_bad_times_are_dropped_but_the_line_stays(string good, string bad)
    {
        // Act
        var line = Expect.Single(WhisperTranscript.Parse(One(Tokens.Replace(good, bad), " Artemis II, flies"), 13_100)!.Lines);

        // Assert
        Assert.That(line.Available, Is.True);
        Assert.That(line.Words, Is.Null);
    }

    [TestCase("not json")]
    [TestCase("{ \"result\": { \"language\": \"en\" } }")]
    public void Output_that_is_not_a_whisper_transcript_gives_nothing(string json)
    {
        Assert.That(WhisperTranscript.Parse(json, 13_100), Is.Null);
    }
}
