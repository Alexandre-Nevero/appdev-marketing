using System.Diagnostics;
using System.Globalization;
using System.Net;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;
using RoughCut.Web.Controllers;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// The landing page's demo projects (/demo/{slug}): real recordings opened in the real editor with the suggestions the
// pipeline found in them (DemoLibraryBuild), every one undecided, decisions in the address, and a final cut that is a
// labelled preview rather than a pretend export.
public sealed class DemoProjectTests
{
    static readonly string[] Slugs = [.. DemoLibrary.Projects.Select(p => p.Slug)];

    static HttpClient Anonymous(TestApp app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static async Task<IHtmlDocument> Page(HttpResponseMessage response) =>
        new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

    static string Folder(string slug, [System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(here)!); dir is not null; dir = dir.Parent)
        {
            var folder = Path.Combine(dir.FullName, "src", "RoughCut.Web", "wwwroot", "media", "demos", slug);
            if (Directory.Exists(folder)) return folder;
        }
        throw new DirectoryNotFoundException($"wwwroot/media/demos/{slug}");
    }

    static DemoRecording Recording(string slug) =>
        DemoLibrary.Deserialize(File.ReadAllText(Path.Combine(Folder(slug), "demo.json")))!;

    [Test]
    public async Task Landing_lists_the_sample_and_every_demo_project_with_working_media()
    {
        using var app = new TestApp(environment: "Production");
        var client = Anonymous(app);
        var page = await Page(await client.GetAsync("/"));

        var section = page.QuerySelector("section#demos")!;
        Assert.That(section.QuerySelector("h2")!.TextContent.Trim(), Is.EqualTo("See what Cutlist can do."));
        var cards = section.QuerySelectorAll("[data-dm]");
        Assert.That(cards.Select(c => c.QuerySelector(".dm-scenario")!.TextContent.Trim()),
            Is.EqualTo(["Creator introduction", "Podcast recording", "Educational lesson", "Product walkthrough"]));
        Assert.That(cards.Select(c => c.QuerySelector("a.dm-try")!.GetAttribute("href")),
            Is.EqualTo(["/demo?fresh=true", .. Slugs.Select(s => $"/demo/{s}")]));

        foreach (var card in cards)
        {
            Assert.That(card.QuerySelector("a.dm-try")!.TextContent.Trim(), Is.EqualTo("Try demo"));
            var poster = card.QuerySelector(".dm-thumb img")!;
            Assert.That(poster.GetAttribute("loading"), Is.EqualTo("lazy"));
            // The preview clip loads only when asked for: no src until hover, and preload none.
            var video = card.QuerySelector(".dm-thumb video")!;
            Assert.That(video.GetAttribute("src"), Is.Null);
            Assert.That(video.GetAttribute("preload"), Is.EqualTo("none"));
            Assert.That(video.HasAttribute("muted"), Is.True);
            foreach (var src in new[] { poster.GetAttribute("src")!, video.GetAttribute("data-src")! })
            {
                using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, src));
                Assert.That(head.StatusCode, Is.EqualTo(HttpStatusCode.OK), src);
            }
            Assert.That(card.QuerySelectorAll(".dm-marks i"), Is.Not.Empty);
        }
    }

    [Test]
    public async Task Each_card_counts_exactly_what_the_pipeline_found()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/"));
        foreach (var slug in Slugs)
        {
            var recording = Recording(slug);
            var card = page.QuerySelectorAll("[data-dm]").Single(c => c.QuerySelector("a.dm-try")!.GetAttribute("href") == $"/demo/{slug}");
            var repeats = recording.Suggestions.Where(s => s.Kind == SuggestionKind.RepeatedTake).ToList();
            Assert.That(card.QuerySelectorAll(".dm-marks i[data-kind='repeat']"), Has.Length.EqualTo(repeats.Sum(s => s.Takes.Count)), slug);
            Assert.That(card.QuerySelectorAll(".dm-marks i[data-kind='pause']"),
                Has.Length.EqualTo(recording.Suggestions.Count(s => s.Kind == SuggestionKind.QuietSection)), slug);
            Assert.That(card.QuerySelector(".dm-length")!.TextContent.Trim(), Is.EqualTo(Timeline.Format(recording.SourceMs)), slug);
            if (repeats.Count > 0)
                Assert.That(card.QuerySelector(".dm-found")!.TextContent, Does.Contain($"{repeats.Count} repeated take"), slug);
        }
    }

    [TestCaseSource(nameof(Slugs))]
    public async Task A_demo_opens_in_the_real_editor_with_every_suggestion_undecided(string slug)
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync($"/demo/{slug}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var editor = await Page(response);
        var recording = Recording(slug);

        Assert.That(editor.QuerySelector("[data-editor]")!.GetAttribute("data-live"), Is.EqualTo("false"));
        var video = editor.QuerySelector("video[data-video]")!;
        Assert.That(video.GetAttribute("src"), Is.EqualTo($"/media/demos/{slug}/{slug}.mp4"));
        Assert.That(video.GetAttribute("poster"), Is.EqualTo($"/media/demos/{slug}/poster.jpg"));
        Assert.That(editor.QuerySelector("input[type='file']"), Is.Null);
        Assert.That(editor.QuerySelectorAll("form[method='post']"), Is.Empty, "a demo never posts anything");
        Assert.That(editor.Body!.TextContent, Does.Contain("Demo project. A real NASA recording"));

        // BR-001: every suggestion the pipeline found is there, and none is decided for the visitor.
        var articles = editor.QuerySelectorAll("article[data-detail]");
        Assert.That(articles, Has.Length.EqualTo(recording.Suggestions.Count));
        Expect.Each(articles, a => Assert.That(a.GetAttribute("data-value"), Is.EqualTo("pending")));
        Assert.That(editor.QuerySelector("article[data-detail='1'] a[href*='d1=']")!.GetAttribute("href"), Does.StartWith($"/demo/{slug}?"));

        // The editor's data carries the pipeline's transcript and the demo's own waveform.
        var data = editor.QuerySelector("[data-editor-data], script[type='application/json']")?.TextContent ?? editor.DocumentElement.OuterHtml;
        Assert.That(data, Does.Contain($"/media/demos/{slug}/peaks.json"));
    }

    [TestCaseSource(nameof(Slugs))]
    public async Task A_decision_in_the_address_is_applied_and_carried_to_the_final_cut(string slug)
    {
        using var app = new TestApp(environment: "Production");
        var client = Anonymous(app);
        var recording = Recording(slug);
        var first = recording.Suggestions[0];
        var choice = first.Kind == SuggestionKind.RepeatedTake ? "t2" : "removed";

        var editor = await Page(await client.GetAsync($"/demo/{slug}?d1={choice}"));
        Assert.That(editor.QuerySelector("article[data-detail='1']")!.GetAttribute("data-value"), Is.EqualTo(choice));

        var exportHref = editor.QuerySelector(".ed-top a[data-export]")!.GetAttribute("href")!;
        Assert.That(exportHref, Does.StartWith($"/demo/{slug}/export?").And.Contain($"d1={choice}"));
        var final = await Page(await client.GetAsync(exportHref));
        var cut = first.Kind == SuggestionKind.RepeatedTake ? first.Takes[0] : null;
        var (start, end) = cut is not null ? (cut.StartMs, cut.EndMs) : (first.StartMs, first.EndMs);
        Assert.That(final.QuerySelectorAll(".fc-cut-list li"), Has.Length.EqualTo(1));
        Assert.That(final.QuerySelector(".fc-cut-list [data-fc-seek]")!.GetAttribute("data-fc-seek"), Is.EqualTo(start.ToString(CultureInfo.InvariantCulture)));
        Assert.That(final.QuerySelector("[data-fc-player]")!.GetAttribute("data-skips"), Is.EqualTo($"[[{start},{end}]]"));
    }

    // The final cut is honest about being a demo: a real skip-the-cuts preview, a Preview label, and no export button
    // that would pretend to render (the sample's fixture states are not offered).
    [TestCaseSource(nameof(Slugs))]
    public async Task The_demo_final_cut_is_a_labelled_preview_without_a_pretend_export(string slug)
    {
        using var app = new TestApp(environment: "Production");
        var all = string.Join('&', Recording(slug).Suggestions.Select((s, i) => $"d{i + 1}=kept"));
        var page = await Page(await Anonymous(app).GetAsync($"/demo/{slug}/export?{all}"));

        Assert.That(page.QuerySelector("h1")!.TextContent.Trim(), Is.EqualTo("Final cut"));
        var end = page.QuerySelector(".fc-demo-end")!;
        Assert.That(end.TextContent, Does.Contain("Preview").And.Contain("Demo projects stop before export"));
        Assert.That(page.QuerySelectorAll("a[href*='state=']"), Is.Empty);
        Assert.That(page.QuerySelectorAll("form[method='post']"), Is.Empty);
        Assert.That(page.QuerySelector("video[data-fc-video]")!.GetAttribute("src"), Is.EqualTo($"/media/demos/{slug}/{slug}.mp4"));
        Assert.That(page.QuerySelector(".fc-cuts")!.TextContent, Does.Contain("Nothing. Your cut is the whole recording."));
    }

    [TestCase("/demo/nope")]
    [TestCase("/demo/nope/export")]
    [TestCase("/demo/Podcast")]
    public async Task An_unknown_demo_is_not_found(string path)
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    // demo.json is the pipeline's output for the clip beside it: times inside the recording, takes inside their
    // suggestion, the configured Whisper model, and no decision stored anywhere.
    [TestCaseSource(nameof(Slugs))]
    public void Demo_data_is_consistent_with_its_recording(string slug)
    {
        var recording = Recording(slug);
        Assert.That(recording.SourceMs, Is.GreaterThan(30_000).And.LessThan(180_000));
        Assert.That(recording.Suggestions, Is.Not.Empty);
        foreach (var s in recording.Suggestions)
        {
            Assert.That(s.StartMs, Is.GreaterThanOrEqualTo(0));
            Assert.That(s.EndMs, Is.LessThanOrEqualTo(recording.SourceMs).And.GreaterThan(s.StartMs));
            Expect.Each(s.Takes, t => Assert.That(t.StartMs >= s.StartMs && t.EndMs <= s.EndMs && t.EndMs > t.StartMs, Is.True));
            if (s.Kind == SuggestionKind.RepeatedTake)
                Assert.That(s.Takes, Has.Count.EqualTo(2).And.All.Matches<DemoTake>(t => !string.IsNullOrWhiteSpace(t.Words)));
        }
        Assert.That(recording.Transcript.Where(l => l.StartMs is not null).Select(l => l.StartMs!.Value), Is.Ordered);
        Expect.Each(recording.Transcript, l => Assert.That(l.EndMs ?? 0, Is.LessThanOrEqualTo(recording.SourceMs)));
        Assert.That(recording.Analysis.Transcriber, Is.EqualTo("whisper.cpp"));
        Assert.That(recording.Analysis.ModelSha256, Is.EqualTo("60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"));
        Assert.That(recording.Analysis.ThresholdDbfs, Is.EqualTo(RoughCut.Web.Analysis.DetectorSettings.Default.ThresholdDbfs));
        Assert.That(File.Exists(Path.Combine(Folder(slug), "peaks.json")), Is.True);
        Assert.That(new FileInfo(Path.Combine(Folder(slug), $"{slug}.mp4")).Length, Is.LessThan(12 * 1024 * 1024), "keep demo clips light");
    }

    // The clip on disk is the one the data was made from: same length to the millisecond tolerance of the probe.
    [Category("RealMedia")]
    [TestCaseSource(nameof(Slugs))]
    public async Task Demo_clip_matches_its_data_and_has_audio(string slug)
    {
        var info = new ProcessStartInfo(TestTools.Ffprobe(), ["-v", "error", "-show_entries", "format=duration:stream=codec_type",
            "-of", "csv=p=0", Path.Combine(Folder(slug), $"{slug}.mp4")]) { RedirectStandardOutput = true };
        using var probe = Process.Start(info)!;
        var output = await probe.StandardOutput.ReadToEndAsync();
        await probe.WaitForExitAsync();
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.That(lines, Does.Contain("video").And.Contain("audio"));
        var seconds = double.Parse(lines.Last(l => l.Contains('.')), CultureInfo.InvariantCulture);
        Assert.That(seconds * 1000, Is.EqualTo(Recording(slug).SourceMs).Within(100));
    }
}
