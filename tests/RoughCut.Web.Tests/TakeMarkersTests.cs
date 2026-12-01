using RoughCut.Web.Analysis;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Tests;

// FRD F-003: "Transcript/pause boundaries may propose take markers; the user must confirm or adjust them."
// Team rule: a line restarts a take when its first 3 words (case ignored, punctuation kept) equal the first
// 3 words of one of the 3 lines before it. Expected ranges below are worked out by hand from the line times.
public sealed class TakeMarkersTests
{
    static PlanRange R(long start, long end) => new(start, end);

    // Lines one second apart: line i covers [i*1000, (i+1)*1000).
    static IReadOnlyList<MarkerLine> Lines(params string[] texts) =>
        [.. texts.Select((text, i) => new MarkerLine(R(i * 1000L, (i + 1) * 1000L), text))];

    static IReadOnlyList<IReadOnlyList<PlanRange>> Propose(IReadOnlyList<MarkerLine> lines) => TakeMarkers.Propose(lines);

    [Fact]
    public void The_speech_fixture_restart_is_proposed_as_two_takes()
    {
        // The real whisper lines for Fixtures/Media/speech.mp4.
        var lines = new[]
        {
            new MarkerLine(R(0, 3000), "Hello, this is Take 1."),
            new MarkerLine(R(3000, 6000), "Today we learn about recursion."),
            new MarkerLine(R(6000, 8000), "Hello, this is Take 2."),
            new MarkerLine(R(8000, 12000), "Today we learn about recursion, step by step."),
        };

        // Take 1 runs from its first line to the restart; take 2 spans as many lines (2) as take 1.
        Assert.Equal([[R(0, 6000), R(6000, 12000)]], Propose(lines));
    }

    [Fact]
    public void Three_attempts_in_a_row_become_one_section_of_three_takes()
    {
        var lines = Lines("so first we open it", "and look inside", "so first we open the box", "and look inside it",
            "so first we open it carefully", "and look inside again");

        Assert.Equal([[R(0, 2000), R(2000, 4000), R(4000, 6000)]], Propose(lines));
    }

    [Fact]
    public void Lines_with_fewer_than_three_words_never_start_a_take()
    {
        Assert.Empty(Propose(Lines("Okay.", "Right, so", "Okay.", "Right, so")));
    }

    [Fact]
    public void A_restart_three_lines_back_is_found_and_the_last_take_stops_at_the_transcript_end()
    {
        // Take 1 spans 3 lines, but only one line follows the restart.
        Assert.Equal([[R(0, 3000), R(3000, 4000)]],
            Propose(Lines("we start the loop", "one two three", "four five six", "we start the loop again")));
    }

    [Fact]
    public void A_matching_line_four_lines_back_is_too_far()
    {
        Assert.Empty(Propose(Lines("we start the loop", "one two three", "four five six", "seven eight nine",
            "we start the loop again")));
    }

    [Fact]
    public void Case_is_ignored_but_punctuation_is_kept()
    {
        Assert.Single(Propose(Lines("Hello, this is it", "HELLO, THIS IS it")));
        Assert.Empty(Propose(Lines("Hello, this is it", "Hello this is it")));
    }

    [Fact]
    public void Separate_restarts_later_on_become_separate_sections()
    {
        var lines = Lines("we need three steps", "we need three steps now", "then the loop ends", "one two three",
            "then the loop ends here");

        Assert.Equal([[R(0, 1000), R(1000, 2000)], [R(2000, 4000), R(4000, 5000)]], Propose(lines));
    }

    [Fact]
    public void A_line_repeating_inside_a_proposed_take_does_not_start_an_overlapping_section()
    {
        // Line 3 repeats line 1, which lies inside take 1 of the first proposal: no second, overlapping section.
        var lines = Lines("hello this is take", "today we learn loops", "hello this is take two", "today we learn loops again");

        Assert.Equal([[R(0, 2000), R(2000, 4000)]], Propose(lines));
    }

    [Fact]
    public void Back_to_back_one_line_attempts_chain_from_the_nearest_earlier_match()
    {
        // Line 2 matches both line 0 and line 1; the nearest (line 1) is the take it restarts.
        Assert.Equal([[R(0, 1000), R(1000, 2000), R(2000, 3000)]],
            Propose(Lines("we start now", "we start now again", "we start now once more")));
    }

    [Fact]
    public void Lines_starting_at_the_same_moment_would_make_an_empty_take_so_nothing_is_proposed()
    {
        Assert.Empty(Propose([new MarkerLine(R(0, 1000), "we start now"), new MarkerLine(R(0, 1500), "we start now again")]));
    }

    [Fact]
    public void No_repeated_openings_means_no_proposals()
    {
        Assert.Empty(Propose(Lines("we start the loop", "then we stop it", "and that is all")));
    }
}
