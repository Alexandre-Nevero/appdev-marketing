using RoughCut.Web.Analysis;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// F-003 transcript-proposed takes: phrases said again are found word by word and proposed as groups of takes. Nothing
// is grouped or cut until the owner confirms (BR-001); takes cover only their own words.
public sealed class RetakeProposerTests
{
    // Words 400 ms apart, 300 ms long, with cuts in the middle of each 100 ms gap.
    static RetakeProposer.Line Line(int index, long startMs, string text)
    {
        var words = text.Split(' ').Select((word, i) =>
        {
            var start = startMs + i * 400;
            return new TranscriptWord(word, start, start + 300, start - 50, start + 350);
        }).ToList();
        return new(index, true, words);
    }

    static IReadOnlyList<RetakeProposer.Proposal> Propose(params RetakeProposer.Line[] lines) => RetakeProposer.Propose(lines, []);

    [Test]
    public void A_restart_inside_one_line_is_proposed_with_the_fumble_in_the_first_take()
    {
        // Act
        var proposal = Expect.Single(Propose(Line(0, 1_000, "we launched in sorry we launched in March")));

        // Assert
        Assert.That(proposal.Takes.Select(t => t.Text), Is.EqualTo(["we launched in sorry", "we launched in March"]));
        // Back to back, so removing the first take leaves exactly "we launched in March".
        Assert.That(proposal.Takes[0].EndMs, Is.EqualTo(proposal.Takes[1].StartMs));
        Assert.That((proposal.Takes[0].StartMs, proposal.Takes[1].EndMs), Is.EqualTo((950L, 1_000L + 7 * 400 + 350)));
    }

    [Test]
    public void A_phrase_said_again_later_is_proposed_as_just_the_repeated_words()
    {
        var proposals = Propose(
            Line(0, 0, "Artemis II is the first crude flight of the Orion spacecraft and the crew"),
            Line(1, 30_000, "of course this is the first crude flight of the Orion spacecraft so"));

        var proposal = Expect.Single(proposals);
        Assert.That(proposal.Takes.Select(t => t.Text), Is.EqualTo([
            "is the first crude flight of the Orion spacecraft",
            "is the first crude flight of the Orion spacecraft",
        ]));
        Assert.That(proposal.MatchedWords, Is.EqualTo(9));
    }

    [TestCase("and then of the and then of the")]                         // only common words
    [TestCase("the rocket launched and later the rocket landed")]         // two words, far apart in words
    [TestCase("the rocket launched and the rocket landed")]               // two words, not straight after each other
    [TestCase("very very good")]                                          // one word
    public void Common_or_short_matches_are_not_proposed(string text)
    {
        Assert.That(Propose(Line(0, 0, text)), Is.Empty);
    }

    [Test]
    public void Hesitation_sounds_do_not_hide_a_restart()
    {
        // Act
        var proposal = Expect.Single(Propose(Line(0, 0, "um we launched uh we launched in March")));

        // Assert
        // The "uh" goes with the first take, so removing it leaves no stray hesitation.
        Assert.That(proposal.Takes.Select(t => t.Text), Is.EqualTo(["we launched uh", "we launched"]));
        Assert.That(proposal.Takes[0].EndMs, Is.EqualTo(proposal.Takes[1].StartMs));
    }

    [Test]
    public void A_phrase_more_than_a_minute_later_is_not_proposed()
    {
        Assert.That(Propose(
            Line(0, 0, "the first crude flight of the Orion spacecraft"),
            Line(1, 70_000, "the first crude flight of the Orion spacecraft")), Is.Empty);
    }

    [Test]
    public void Lines_without_usable_word_times_and_confirmed_takes_are_left_out()
    {
        // Act
        var restart = Line(0, 0, "we launched in we launched in March");

        // Assert
        Assert.That(Propose(restart with { Available = false }), Is.Empty);
        Assert.That(Propose(restart with { Words = null }), Is.Empty);
        Assert.That(RetakeProposer.Propose([restart], [(0, 2_000)]), Is.Empty, "already inside a confirmed section");
    }

    [Test]
    public void The_same_transcript_always_gives_the_same_proposal_key()
    {
        var line = Line(0, 0, "we launched in we launched in March");

        var first = Expect.Single(Propose(line)).Key;
        var second = Expect.Single(Propose(line)).Key;
        Assert.That(second, Is.EqualTo(first));
    }

    [Test]
    public void Proposal_keys_parse_into_ranges_and_reject_malformed_input()
    {
        Assert.That(RetakeProposer.Ranges("1440-5000|40100-40860|40860-42610"),
            Is.EqualTo(new[] { (1440L, 5000L), (40100L, 40860L), (40860L, 42610L) }));
        Assert.That(RetakeProposer.Ranges(null), Is.Null);
        Assert.That(RetakeProposer.Ranges(""), Is.Null);
        Assert.That(RetakeProposer.Ranges("1440-5000"), Is.Null, "one take is not a proposal");
        Assert.That(RetakeProposer.Ranges("5000-1440|6000-7000"), Is.Null, "reversed range");
        Assert.That(RetakeProposer.Ranges("1000-1000|2000-3000"), Is.Null, "empty range");
        Assert.That(RetakeProposer.Ranges("abc-5000|6000-7000"), Is.Null);
        Assert.That(RetakeProposer.Ranges("-100-5000|6000-7000"), Is.Null);
    }

    // The bundled sample (wwwroot/media/sample/README.md): "the first crude flight of the Orion spacecraft" is said at
    // 1.4 s and again at 40.9 s, both inside longer whisper lines, and at 40.1 s the speaker restarts inside the line
    // ("the first flight, the first crude flight"). Real whisper.cpp output (ggml-base), cut points from word edges.
    [Test]
    public void The_samples_three_attempts_come_out_as_one_group()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Transcripts", "sample-whisper.json"));
        var parsed = WhisperTranscript.Parse(json, sourceDurationMs: 69_820)!;
        var words = WordTimes.Place(parsed.Lines, null, 69_820);
        var lines = parsed.Lines.Select((l, i) => new RetakeProposer.Line(i, l.Available, words[i]));

        var proposals = RetakeProposer.Propose(lines, []);

        var group = Expect.Single(proposals, p => p.Takes[0].StartMs < 5_000);
        Assert.That(group.Takes.Select(t => t.Text), Is.EqualTo([
            "the first crude flight of the Orion spacecraft,",
            "the first flight,",
            "the first crude flight of the Orion spacecraft,",
        ]));
        var expected = new[] { (1_440L, 5_000L), (40_100L, 40_860L), (40_860L, 42_610L) };
        foreach (var (take, (start, end)) in group.Takes.Zip(expected))
        {
            Assert.That(take.StartMs, Is.EqualTo(start).Within(200), take.Text);
            Assert.That(take.EndMs, Is.EqualTo(end).Within(200), take.Text);
        }
        foreach (var other in proposals.Where(p => p != group))
            TestContext.Out.WriteLine("Also proposed: " + string.Join("  |  ", other.Takes.Select(t => $"{t.StartMs}-{t.EndMs} {t.Text}")));
    }
}
