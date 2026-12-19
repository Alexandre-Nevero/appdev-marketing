using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// The pure parts of the editor redesign: extra footage before and after speech, and the export sizes.
public sealed class EditorFeatureTests
{
    static TranscriptLine Line(long? start, long? end, string text, bool available = true) =>
        new() { Index = 0, StartMs = start, EndMs = end, Available = available, RawText = text, Text = text };

    // ---- Extra footage ----------------------------------------------------------------------------

    [Test]
    public void Silence_before_the_first_word_and_after_the_last_is_proposed_with_breathing_room()
    {
        // Act
        var spans = ExtraFootage.Find([Line(4000, 9000, "Hello there."), Line(9000, 20000, "That is all.")], 30000);

        // Assert
        Assert.That(spans, Is.EqualTo(new[]
        {
            new ExtraFootage.Span(0, 4000, 0, 4000 - ExtraFootage.LeadMs),
            new ExtraFootage.Span(20000, 30000, 20000 + ExtraFootage.TailMs, 30000),
        }));
    }

    [Test]
    public void Short_lead_ins_and_tails_are_normal_and_not_suggested()
    {
        // Act
        var spans = ExtraFootage.Find([Line(1000, 28800, "Hello.")], 30000);

        // Assert
        Assert.That(spans, Is.Empty);
    }

    [Test]
    public void Bracketed_tags_and_unusable_lines_are_not_speech()
    {
        var spans = ExtraFootage.Find(
        [
            Line(0, 3000, "[BLANK_AUDIO]"),
            Line(500, 2500, "(music)"),
            Line(100, 900, "Too early.", available: false),
            Line(5000, 8000, "Now I start."),
        ], 8000);

        Assert.That(spans, Has.Count.EqualTo(1));
        Assert.That(spans[0].SilentStartMs, Is.EqualTo(0));
        Assert.That(spans[0].SilentEndMs, Is.EqualTo(5000));
    }

    [Test]
    public void Nothing_said_or_no_duration_suggests_nothing()
    {
        Assert.That(ExtraFootage.Find([Line(0, 3000, "[BLANK_AUDIO]")], 10000), Is.Empty);
        Assert.That(ExtraFootage.Find([], 10000), Is.Empty);
        Assert.That(ExtraFootage.Find([Line(0, 3000, "Hello.")], 0), Is.Empty);
    }

    // ---- Export sizes -----------------------------------------------------------------------------

    [Test]
    public void Export_sizes_offer_the_source_size_and_each_smaller_height()
    {
        Assert.That(ExportService.SizesFor(2160), Is.EqualTo(new int?[] { null, 1080, 720 }));
        Assert.That(ExportService.SizesFor(1080), Is.EqualTo(new int?[] { null, 720 }));
        Assert.That(ExportService.SizesFor(720), Is.EqualTo(new int?[] { null }));
        Assert.That(ExportService.SizesFor(540), Is.EqualTo(new int?[] { null }));
    }

    [TestCase(null, "render:abc")]
    [TestCase(720, "render:abc:720")]
    [TestCase(1080, "render:abc:1080")]
    public void A_render_key_round_trips_its_digest_and_height(int? height, string key)
    {
        Assert.That(ExportService.RequestKey("abc", height), Is.EqualTo(key));
        Assert.That(ExportService.ParseKey(key), Is.EqualTo(("abc", height)));
    }

    [TestCase("import:abc")]
    [TestCase("render:abc:480")]      // not an offered height
    [TestCase("render:abc:big")]
    [TestCase("render:abc:720:1")]
    public void Anything_else_is_not_a_render_key(string key)
    {
        Assert.That(ExportService.ParseKey(key), Is.Null);
    }

    [Test]
    public void A_smaller_export_scales_the_joined_video_and_keeps_the_aspect_ratio()
    {
        // Act
        var kept = new[] { new PlanRange(0, 1500), new PlanRange(3500, 6000) };

        // Assert
        Assert.That(RenderPlan.Filter(kept), Does.Not.Contain("scale="));
        Assert.That(RenderPlan.Filter(kept, 720), Does.Contain("scale=-2:720:flags=lanczos[v]"));
    }
}
