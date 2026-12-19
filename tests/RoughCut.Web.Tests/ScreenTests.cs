using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

public sealed class ScreenTests
{
    // One signed-in Development app for every test in this fixture (started once, stopped after the last one).
    static SignedInApp dev = null!;

    [OneTimeSetUp]
    public static async Task StartAppAsync()
    {
        dev = new SignedInApp();
        await dev.InitializeAsync();
    }

    [OneTimeTearDown]
    public static Task StopAppAsync() => dev.DisposeAsync();

    [Test]
    public async Task Source_review_opens_the_first_undecided_suggestion_with_playback_and_choices_together()
    {
        var page = await Load("/preview/source");

        var card = Expect.Single(page.QuerySelectorAll("article[data-detail]:not([hidden])"));
        Assert.That(card.TextContent, Does.Contain("Take 2 leaves out the name Artemis II"));
        Assert.That(card.TextContent, Does.Contain("Play take 1"));
        Assert.That(card.TextContent, Does.Contain("Keep take 2"));
        Assert.That(card.TextContent, Does.Contain("Keep both"));
        Assert.That(page.QuerySelectorAll("nav[aria-label='Editing steps'] a[href^='/preview/export']"), Is.Empty);
    }

    [Test]
    public async Task Review_timeline_names_each_cue_and_shows_both_endpoints()
    {
        var page = await Load("/demo/source?d1=pending&d2=removed");
        var cues = page.QuerySelectorAll(".ed-tl button.ed-mark[data-cue]");
        Assert.That(cues.Length, Is.EqualTo(3));
        Expect.Each(cues, c => Assert.That(c.GetAttribute("type"), Is.EqualTo("button")));
        Assert.That(cues.Select(c => c.QuerySelector(".ed-mark-label")!.TextContent), Is.EqualTo(["Take 1", "Take 2", "Quiet section"]));
        Assert.That(cues.Select(c => c.GetAttribute("data-state")), Is.EqualTo(["pending", "pending", "removed"]));
        Assert.That(cues.Select(c => c.GetAttribute("data-cue")), Is.EqualTo(["1", "1", "2"]));
        Assert.That(cues[0].TextContent, Does.Contain("To decide"));
        Assert.That(cues[2].TextContent, Does.Contain("Removed"));
        Assert.That(page.QuerySelector("[data-total]")!.TextContent.Trim(), Is.EqualTo("01:09.8"));
    }

    [Test]
    public async Task Suggestions_pair_each_icon_with_its_type_decision_and_recording_time()
    {
        var page = await Load("/demo/source?d1=pending&d2=removed");
        var rows = page.QuerySelectorAll("#suggestions .ed-item");
        Assert.That(rows.Length, Is.EqualTo(2));
        Assert.That(rows[0].QuerySelector(".ed-item-kind")?.TextContent, Is.EqualTo("Repeated take"));
        Assert.That(rows[0].QuerySelector("[data-word]")?.TextContent, Is.EqualTo("To review"));
        Assert.That(rows[1].QuerySelector(".ed-item-kind")?.TextContent, Is.EqualTo("Long pause"));
        Assert.That(rows[1].QuerySelector("[data-word]")?.TextContent, Is.EqualTo("Cut"));
        foreach (var row in rows)
        {
            Assert.That(row.QuerySelector("svg[aria-hidden=true] use"), Is.Not.Null);
            Assert.That(row.QuerySelector(".ed-item-tc")?.TextContent, Is.Not.Empty);
        }
        Assert.That(page.QuerySelector("[data-keep-rest]")?.TextContent.Trim(), Is.EqualTo("Keep remaining (1)"));
        var tabs = page.QuerySelectorAll("[role=tablist] [role=tab]");
        Assert.That(tabs.Select(t => t.GetAttribute("data-tab")), Is.EqualTo(["suggestions", "transcript"]));
        var transcript = page.QuerySelector("#panel-transcript ol.transcript");
        Assert.That(string.IsNullOrWhiteSpace(transcript?.GetAttribute("aria-label")), Is.False);
    }

    [Test]
    public async Task Finished_suggestions_still_show_the_decisions_without_a_bulk_action()
    {
        var page = await Load("/demo/source?d1=t2&d2=kept");
        Assert.That(page.QuerySelectorAll("#suggestions [data-word]").Select(t => t.TextContent), Is.EqualTo(["Using take 2", "Kept"]));
        Assert.That(page.QuerySelector("[data-keep-rest]:not([hidden])"), Is.Null);
    }

    [Test]
    public async Task Source_review_without_a_transcript_says_so_and_keeps_manual_review()
    {
        // Act
        var page = await Load("/preview/source?state=asr-failed");

        // Assert
        Assert.That(page.Body!.TextContent, Does.Contain("No usable transcript"));
        Assert.That(page.Body.TextContent, Does.Contain("A local processing dependency is unavailable. Check setup."));
        Assert.That(page.QuerySelectorAll("#suggestions > li"), Has.Exactly(1).Items);
        Assert.That(page.QuerySelector("main a[href='/preview/setup']"), Is.Not.Null);
    }

    [Test]
    public async Task Source_review_with_no_suggestions_keeps_everything()
    {
        // Act
        var page = await Load("/preview/source?state=no-suggestions");

        // Assert
        Assert.That(page.QuerySelectorAll("#suggestions > li"), Is.Empty);
        Assert.That(page.Body!.TextContent, Does.Contain("keeps the whole recording"));
    }

    [Test]
    public async Task Cut_plan_refuses_approval_while_suggestions_are_pending()
    {
        // Act
        var page = await Load("/preview/plan");   // the plan is checked on the final-cut page

        // Assert
        Assert.That(page.QuerySelector("main h1")!.TextContent.Trim(), Is.EqualTo("Final cut"));
        Assert.That(page.Body!.TextContent, Does.Contain("Suggestions still open"));
        Assert.That(page.QuerySelector("a[href*='state=ready']"), Is.Null);   // no Export until they are decided or kept
        Assert.That(page.QuerySelector(".fc-step a[href*='d1=kept']")!.TextContent.Trim(), Is.EqualTo("Keep them as they are"));
    }

    [Test]
    public async Task Cut_plan_shows_the_planned_runtime_once_every_suggestion_is_decided()
    {
        // Act
        var page = await Load("/preview/export?d1=t2&d2=removed");

        // Assert
        Assert.That(page.QuerySelector(".fc-numbers")!.TextContent, Does.Contain("01:09.8"));
        Assert.That(page.QuerySelector(".fc-numbers")!.TextContent, Does.Contain("00:59.5"));
        Assert.That(page.QuerySelectorAll(".fc-cut-list > li").Length, Is.EqualTo(2));
        Assert.That(page.QuerySelector("a[href*='state=ready']")!.TextContent.Trim(), Is.EqualTo("Export video"));
    }

    [Test]
    public async Task A_revoked_approval_is_shown_as_revoked_with_its_reason()
    {
        // Act
        var page = await Load("/preview/export?state=stale");

        // Assert
        Assert.That(page.Body!.TextContent, Does.Contain("This project changed. Review the current version."));
        Assert.That(page.Body!.TextContent, Does.Contain("Suggestion 2 changed after plan 7 was approved."));
    }

    [TestCase("failed", "Processing did not finish. No new completed export is available.")]
    [TestCase("cleanup", "Access is blocked, but cleanup is not finished. Retry cleanup.")]
    [TestCase("stale", "superseded")]
    public async Task Export_states_use_the_FRD_wording(string state, string text)
    {
        // Act
        var page = await Load($"/preview/export?state={state}");

        // Assert
        Assert.That(page.Body!.TextContent, Does.Contain(text));
        Assert.That(page.QuerySelector("a[download]"), Is.Null);
    }

    [Test]
    public async Task A_finished_sample_export_offers_the_download_without_claiming_a_package()
    {
        // Act
        // The sample has no export package; the live package listing is checked end to end.
        var page = await Load("/preview/export?state=ready");

        // Assert
        Assert.That(page.QuerySelector("#package"), Is.Null);
        Assert.That(page.QuerySelector("a[download]"), Is.Not.Null);
    }

    [Test]
    public async Task Download_is_not_offered_for_a_draft()
    {
        // Act
        var page = await Load("/preview/export");

        // Assert
        Assert.That(page.QuerySelector("a[download]"), Is.Null);
        Assert.That(page.Body!.TextContent, Does.Contain("Suggestions still open"));
    }

    // The sample keeps its choices in the URL: Export on the final-cut page leads to the matching pre-made cut.
    [Test]
    public async Task Sample_export_preserves_the_reviewed_cut()
    {
        var draft = await Load("/preview/export?d1=t1&d2=kept");
        Assert.That(draft.QuerySelectorAll(".fc-cut-list > li"), Has.Exactly(1).Items);
        Assert.That(draft.QuerySelector(".fc-numbers")!.TextContent, Does.Contain("01:06.3"));

        var export = await Load(draft.QuerySelector("a[href*='state=ready']")!.GetAttribute("href")!);
        Assert.That(export.QuerySelector(".fc-done-stats .fc-good")!.TextContent, Does.Contain("01:06.3"));
        Assert.That(export.QuerySelector("a[download]")!.GetAttribute("href"), Is.EqualTo("/media/sample/cuts/cut-d1t1-d2kept.mp4"));
    }

    [Test]
    public async Task Missing_ffmpeg_has_a_real_recovery_link()
    {
        // Act
        var page = await Load("/preview/setup?state=missing");

        // Assert
        Assert.That(page.QuerySelector("main a[href='https://ffmpeg.org/download.html']"), Is.Not.Null);
        Assert.That(page.QuerySelector("main button:disabled"), Is.Null);
    }

    [TestCase("missing", "A local processing dependency is unavailable. Check setup.")]
    [TestCase("no-model", "Download the model")]
    [TestCase("manual", "manual review still works")]
    public async Task Setup_names_each_missing_piece(string state, string text)
    {
        // Act
        var page = await Load($"/preview/setup?state={state}");

        // Assert
        Assert.That(page.Body!.TextContent, Does.Contain(text));
    }

    [TestCase("/preview/source")]
    [TestCase("/preview/export")]
    [TestCase("/preview/setup")]
    public async Task Previews_are_not_served_outside_development(string path)
    {
        using var app = new TestApp(environment: "Production");
        await app.CreateOwnerAsync(SignedInApp.Email, SignedInApp.Password);
        var client = await app.SignedInClientAsync(SignedInApp.Email, SignedInApp.Password);

        Assert.That((await client.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase("/Setup")]
    [TestCase("/Home/Error")]
    [TestCase("/preview/source")]
    [TestCase("/_design-sandbox")]
    public async Task Pages_need_sign_in_by_default(string path)
    {
        // Arrange
        using var app = new TestApp(environment: "Development");
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        var response = await client.GetAsync(path);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!;
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Does.StartWith("/Account/SignIn"));
    }

    [Test]
    public async Task The_sign_in_page_keeps_its_stylesheet()
    {
        // Arrange
        using var app = new TestApp(environment: "Development");
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        var response = await client.GetAsync("/css/cl-pages.css");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Setup_shows_the_real_tool_checks_for_the_owner()
    {
        var page = new HtmlParser().ParseDocument(await dev.Client.GetStringAsync("/Setup"));

        var text = page.Body!.TextContent;
        Assert.That(text, Does.Contain("FFmpeg"));
        Assert.That(text, Does.Contain("whisper.cpp"));
        Assert.That(text, Does.Contain("Speech model"));
        Assert.That(text, Does.Contain(SignedInApp.Email));
        Assert.That(page.QuerySelector("nav[aria-label='Main'] a[href='/Setup'][aria-current='page']"), Is.Not.Null);
    }

    async Task<IDocument> Load(string path)
    {
        var response = await dev.Client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }
}
