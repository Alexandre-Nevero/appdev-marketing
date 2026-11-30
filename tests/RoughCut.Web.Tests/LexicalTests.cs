using RoughCut.Web.Analysis;

namespace RoughCut.Web.Tests;

// F-003 repeated-take comparison (FRD §6.1, Q:matching, TC-003). Lexical overlap only, never meaning.
public sealed class LexicalTests
{
    [Fact]
    public void Tokens_are_NFC_lowercase_and_split_on_whitespace_keeping_punctuation()
    {
        Assert.Equal(["café,", "today", "we", "learn"], Lexical.Tokens("Café,  Today\twe\nLEARN"));
    }

    [Fact]
    public void Identical_text_has_similarity_one()
    {
        Assert.Equal(1.0, Lexical.Similarity("Today we learn recursion.", "today we learn recursion."));
    }

    [Fact]
    public void Similarity_is_one_minus_token_edit_distance_over_the_longer_side()
    {
        // One inserted word in five tokens: 1 - 1/5.
        Assert.Equal(0.8, Lexical.Similarity("today we learn recursion.", "today we learn about recursion."));
    }

    [Fact]
    public void Punctuation_is_part_of_a_token()
    {
        Assert.Equal(0.75, Lexical.Similarity("we learn about recursion.", "we learn about recursion,"));
    }

    [Fact]
    public void An_empty_side_is_ineligible()
    {
        Assert.Null(Lexical.Similarity("", "today we learn"));
        Assert.Null(Lexical.Similarity("today we learn", "   "));
    }

    [Fact]
    public void Reordered_words_are_not_treated_as_the_same()
    {
        // No sorting: swapping two words costs two substitutions.
        Assert.Equal(0.5, Lexical.Similarity("first we test then", "we first test then"));
    }

    [Fact]
    public void One_added_not_can_still_pass_the_threshold_and_is_flagged()
    {
        const string a = "you should call this function with an empty list as input";
        const string b = "you should not call this function with an empty list as input";

        Assert.True(Lexical.Similarity(a, b) >= Lexical.Threshold);
        Assert.Contains("Negation differs: not", Lexical.Flags(a, b));
    }

    [Fact]
    public void Number_differences_are_flagged_with_the_numbers()
    {
        Assert.Contains("Numbers differ: three, four", Lexical.Flags("we need three steps", "we need four steps"));
        Assert.Contains("Numbers differ: 3, 4", Lexical.Flags("we need 3 steps", "we need 4 steps"));
    }

    [Fact]
    public void Unit_differences_are_flagged()
    {
        Assert.Contains("Units differ: km, miles", Lexical.Flags("it is 5 km away", "it is 5 miles away"));
    }

    [Fact]
    public void A_correction_word_in_the_later_take_is_flagged()
    {
        Assert.Contains("Possible correction", Lexical.Flags("the answer is ten", "sorry, the answer is ten"));
        Assert.Contains("Possible correction", Lexical.Flags("the answer is ten", "actually the answer is ten"));
    }

    [Fact]
    public void Matching_text_has_no_flags()
    {
        Assert.Empty(Lexical.Flags("Today we learn recursion.", "today we learn recursion."));
    }

    // ---- pairs (Q:matching) -----------------------------------------------------------------

    [Fact]
    public void Each_take_is_compared_with_up_to_three_earlier_takes_only()
    {
        string[] takes = ["a b c d e f g h i j", "x", "y", "z", "a b c d e f g h i j"];

        // Take 4 is four takes after take 0: too far back, so no pair even though the words match.
        Assert.Empty(Lexical.Pairs(takes));
    }

    [Fact]
    public void Pairs_are_pairwise_with_no_transitive_grouping()
    {
        // 0~1 and 1~2 are each 0.9 similar, but 0 and 2 differ in two words (0.8): no pair 0-2.
        string[] takes = ["a b c d e f g h i j", "a b c d e f g h i x", "a b c d e f g h y x"];

        var pairs = Lexical.Pairs(takes);

        Assert.Equal([(0, 1), (1, 2)], pairs.Select(p => (p.Earlier, p.Later)));
        Assert.All(pairs, p => Assert.Equal(0.9, p.Similarity, 6));
    }

    [Fact]
    public void Takes_without_words_are_skipped()
    {
        Assert.Empty(Lexical.Pairs(["", "", "hello there"]));
    }
}
