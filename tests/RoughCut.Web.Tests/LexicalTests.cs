using RoughCut.Web.Analysis;

namespace RoughCut.Web.Tests;

// F-003 repeated-take comparison (FRD §6.1, Q:matching, TC-003). Lexical overlap only, never meaning.
public sealed class LexicalTests
{
    [Test]
    public void Tokens_are_NFC_lowercase_and_split_on_whitespace_keeping_punctuation()
    {
        Assert.That(Lexical.Tokens("Café,  Today\twe\nLEARN"), Is.EqualTo(["café,", "today", "we", "learn"]));
    }

    [Test]
    public void Identical_text_has_similarity_one()
    {
        Assert.That(Lexical.Similarity("Today we learn recursion.", "today we learn recursion."), Is.EqualTo(1.0));
    }

    [Test]
    public void Similarity_is_one_minus_token_edit_distance_over_the_longer_side()
    {
        // One inserted word in five tokens: 1 - 1/5.
        Assert.That(Lexical.Similarity("today we learn recursion.", "today we learn about recursion."), Is.EqualTo(0.8));
    }

    [Test]
    public void Punctuation_is_part_of_a_token()
    {
        Assert.That(Lexical.Similarity("we learn about recursion.", "we learn about recursion,"), Is.EqualTo(0.75));
    }

    [Test]
    public void An_empty_side_is_ineligible()
    {
        Assert.That(Lexical.Similarity("", "today we learn"), Is.Null);
        Assert.That(Lexical.Similarity("today we learn", "   "), Is.Null);
    }

    [Test]
    public void Reordered_words_are_not_treated_as_the_same()
    {
        // No sorting: swapping two words costs two substitutions.
        Assert.That(Lexical.Similarity("first we test then", "we first test then"), Is.EqualTo(0.5));
    }

    [Test]
    public void One_added_not_can_still_pass_the_threshold_and_is_flagged()
    {
        const string a = "you should call this function with an empty list as input";
        const string b = "you should not call this function with an empty list as input";

        Assert.That(Lexical.Similarity(a, b) >= Lexical.Threshold, Is.True);
        Assert.That(Lexical.Flags(a, b), Does.Contain("Negation differs: not"));
    }

    [Test]
    public void Number_differences_are_flagged_with_the_numbers()
    {
        Assert.That(Lexical.Flags("we need three steps", "we need four steps"), Does.Contain("Numbers differ: three, four"));
        Assert.That(Lexical.Flags("we need 3 steps", "we need 4 steps"), Does.Contain("Numbers differ: 3, 4"));
    }

    [Test]
    public void Unit_differences_are_flagged()
    {
        Assert.That(Lexical.Flags("it is 5 km away", "it is 5 miles away"), Does.Contain("Units differ: km, miles"));
    }

    [Test]
    public void A_correction_word_in_the_later_take_is_flagged()
    {
        Assert.That(Lexical.Flags("the answer is ten", "sorry, the answer is ten"), Does.Contain("Possible correction"));
        Assert.That(Lexical.Flags("the answer is ten", "actually the answer is ten"), Does.Contain("Possible correction"));
    }

    [Test]
    public void Matching_text_has_no_flags()
    {
        Assert.That(Lexical.Flags("Today we learn recursion.", "today we learn recursion."), Is.Empty);
    }

    // ---- pairs (Q:matching) -----------------------------------------------------------------

    [Test]
    public void Each_take_is_compared_with_up_to_three_earlier_takes_only()
    {
        // Act
        string[] takes = ["a b c d e f g h i j", "x", "y", "z", "a b c d e f g h i j"];

        // Assert
        // Take 4 is four takes after take 0: too far back, so no pair even though the words match.
        Assert.That(Lexical.Pairs(takes), Is.Empty);
    }

    [Test]
    public void Pairs_are_pairwise_with_no_transitive_grouping()
    {
        // Arrange
        // 0~1 and 1~2 are each 0.9 similar, but 0 and 2 differ in two words (0.8): no pair 0-2.
        string[] takes = ["a b c d e f g h i j", "a b c d e f g h i x", "a b c d e f g h y x"];

        // Act
        var pairs = Lexical.Pairs(takes);

        // Assert
        Assert.That(pairs.Select(p => (p.Earlier, p.Later)), Is.EqualTo([(0, 1), (1, 2)]));
        Expect.Each(pairs, p => Assert.That(p.Similarity, Is.EqualTo(0.9).Within(1e-6)));
    }

    [Test]
    public void Takes_without_words_are_skipped()
    {
        Assert.That(Lexical.Pairs(["", "", "hello there"]), Is.Empty);
    }

    [Test]
    public void Threshold_zero_pairs_every_non_empty_take_within_the_look_back_and_keeps_the_score()
    {
        // Act
        string[] takes = ["we launched in sorry", "we launched in March with the new crew"];

        // Assert
        Assert.That(Lexical.Pairs(takes), Is.Empty, "below the manual 0.85 gate");
        var pair = Expect.Single(Lexical.Pairs(takes, threshold: 0));
        Assert.That((pair.Earlier, pair.Later), Is.EqualTo((0, 1)));
        Assert.That(pair.Similarity, Is.EqualTo(Lexical.Similarity(takes[0], takes[1])!.Value).Within(1e-6));
        Assert.That(Lexical.Pairs(["", "non empty"], threshold: 0), Is.Empty, "an empty side is still ineligible");
    }
}
