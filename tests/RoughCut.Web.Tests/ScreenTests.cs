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
        Assert.That(card.TextContent, Does.Contain("Use take 2"));
        Assert.That(card.TextContent, Does.Contain("Keep both"));
        Assert.That(page.QuerySelectorAll("nav[aria-label='Editing steps'] a[href^='/preview/export']"), Is.Empty);
    }

    [Test]
    public async Task Review_timeline_names_each_cue_and_shows_both_endpoints()
    {
        var page = await Load("/demo/source?d1=pending&d2=removed");
        var cues = page.QuerySelectorAll(".strip-wrap button[data-cue]");
        Assert.That(cues.Length, Is.EqualTo(3));
        Expect.Each(cues, c => Assert.That(c.GetAttribute("type"), Is.EqualTo("button")));
        Assert.That(cues[0].TextContent, Does.Contain("Take 1").IgnoreCase);
        Assert.That(cues[1].TextContent, Does.Contain("Take 2").IgnoreCase);
        Assert.That(cues[2].TextContent, Does.Contain("Quiet section").IgnoreCase);
        Assert.That(cues[0].TextContent, Does.Contain("To decide").IgnoreCase);
        Assert.That(cues[1].TextContent, Does.Contain("To decide").IgnoreCase);
        Assert.That(cues[2].TextContent, Does.Contain("Removed").IgnoreCase);
        Assert.That(cues[0].GetAttribute("data-take"), Is.EqualTo("1"));
        Assert.That(cues[1].GetAttribute("data-take"), Is.EqualTo("2"));
        Assert.That(cues[0].GetAttribute("data-s"), Is.EqualTo("1"));
        Assert.That(cues[1].GetAttribute("data-s"), Is.EqualTo("1"));
        Assert.That(cues[2].GetAttribute("data-s"), Is.EqualTo("2"));
        var ruler = page.QuerySelectorAll(".strip-wrap .ruler span");
        Assert.That(ruler[0].TextContent.Trim(), Is.EqualTo("00:00"));
        Assert.That(ruler[ruler.Length - 1].TextContent.Trim(), Is.EqualTo("01:09.8"));
    }

    [Test]
    public async Task Suggestions_pair_each_icon_with_its_type_decision_and_recording_time()
    {
        var page = await Load("/demo/source?d1=pending&d2=removed");
        var rows = page.QuerySelectorAll("#suggestions button");
        Assert.That(rows.Length, Is.EqualTo(2));
        Assert.That(rows[0].QuerySelector(".d5r-item-kind")?.TextContent, Is.EqualTo("Retake"));
        Assert.That(rows[0].QuerySelector("[data-word]")?.TextContent, Is.EqualTo("To decide"));
        Assert.That(rows[1].QuerySelector(".d5r-item-kind")?.TextContent, Is.EqualTo("Quiet section"));
        Assert.That(rows[1].QuerySelector("[data-word]")?.TextContent, Is.EqualTo("Removed"));
        foreach (var row in rows)
        {
            Assert.That(row.QuerySelector("svg[aria-hidden=true] use"), Is.Not.Null);
            var detail = page.QuerySelector($"[data-detail='{row.GetAttribute("data-select")}'] .d5r-more-time");
            Assert.That(detail!.TextContent, Does.Contain(row.QuerySelector(".d5r-item-tc")!.TextContent));
        }
        Assert.That(page.QuerySelector("[data-keep-rest]")?.TextContent.Trim(), Is.EqualTo("Keep remaining (1)"));
        var tools = page.QuerySelectorAll(".d5r-drawer > summary");
        Assert.That(tools.Select(t => t.TextContent.Trim()), Is.EqualTo(["Timeline", "Transcript"]));
        Expect.Each(tools, t => Assert.That(t.QuerySelector("svg[aria-hidden=true]"), Is.Not.Null));
        // One drawer open at a time, and the transcript scrolls in its own labelled box a keyboard can reach.
        Expect.Each(page.QuerySelectorAll(".d5r-drawer"), d => Assert.That(d.GetAttribute("name"), Is.EqualTo("review-drawers")));
        var transcript = page.QuerySelector(".d5r-drawer ol.transcript");
        Assert.That(transcript?.GetAttribute("tabindex"), Is.EqualTo("0"));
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
        var page = await Load("/preview/source?state=asr-failed");

        Assert.That(page.Body!.TextContent, Does.Contain("No usable transcript"));
        Assert.That(page.Body.TextContent, Does.Contain("A local processing dependency is unavailable. Check setup."));
        Assert.That(page.QuerySelectorAll("#suggestions > li"), Has.Exactly(1).Items);
        Assert.That(page.QuerySelector("main a[href='/preview/setup']"), Is.Not.Null);
    }

    [Test]
    public async Task Source_review_with_no_suggestions_keeps_everything()
    {
        var page = await Load("/preview/source?state=no-suggestions");

        Assert.That(page.QuerySelectorAll("#suggestions > li"), Is.Empty);
        Assert.That(page.Body!.TextContent, Does.Contain("keeps the whole recording"));
    }

    [Test]
    public async Task Cut_plan_refuses_approval_while_suggestions_are_pending()
    {
        var page = await Load("/preview/plan");

        Assert.That(page.Body!.TextContent, Does.Contain("Keep or review remaining suggestions before approving."));
        Assert.That(page.QuerySelector("[data-approve]")!.HasAttribute("disabled"), Is.True);
    }

    [Test]
    public async Task Cut_plan_shows_the_planned_runtime_once_every_suggestion_is_decided()
    {
        var page = await Load("/preview/plan?d1=t2&d2=removed");

        Assert.That(page.QuerySelector(".runtime")!.TextContent, Does.Contain("01:09.8"));
        Assert.That(page.QuerySelector(".runtime")!.TextContent, Does.Contain("00:59.5"));
        Assert.That(page.QuerySelectorAll("#cuts > li").Length, Is.EqualTo(2));
        Assert.That(page.QuerySelector("[data-approve]")!.HasAttribute("disabled"), Is.False);
    }

    [Test]
    public async Task A_revoked_approval_is_shown_as_revoked_with_its_reason()
    {
        var page = await Load("/preview/plan?state=stale");

        Assert.That(page.QuerySelector(".plan-tag")!.TextContent, Does.Contain("revoked"));
        Assert.That(page.Body!.TextContent, Does.Contain("Suggestion 2 changed after plan 7 was approved."));
    }

    [TestCase("failed", "Processing did not finish. No new completed export is available.")]
    [TestCase("cleanup", "Access is blocked, but cleanup is not finished. Retry cleanup.")]
    [TestCase("stale", "superseded")]
    public async Task Export_states_use_the_FRD_wording(string state, string text)
    {
        var page = await Load($"/preview/export?state={state}");

        Assert.That(page.Body!.TextContent, Does.Contain(text));
        Assert.That(page.QuerySelector("a[download]"), Is.Null);
    }

    [Test]
    public async Task A_finished_sample_export_offers_the_download_without_claiming_a_package()
    {
        // The sample has no export package; the live package listing is checked end to end.
        var page = await Load("/preview/export?state=ready");

        Assert.That(page.QuerySelector("#package"), Is.Null);
        Assert.That(page.QuerySelector("a[download]"), Is.Not.Null);
    }

    [Test]
    public async Task Download_is_not_offered_for_a_draft()
    {
        var page = await Load("/preview/export");

        Assert.That(page.QuerySelector("a[download]"), Is.Null);
        Assert.That(page.Body!.TextContent, Does.Contain("Approve your cut"));
    }

    [TestCase(null)]
    [TestCase("1")]
    public async Task Approval_requires_the_flagged_removal_acknowledgement_and_preserves_the_reviewed_cut(string? acknowledged)
    {
        var client = dev.Client;
        const string choices = "d1=t1&d2=kept";
        var draft = new HtmlParser().ParseDocument(await client.GetStringAsync($"/preview/plan?{choices}"));
        var form = draft.QuerySelector("form[data-approve-form]")!;
        Assert.That(form.GetAttribute("method")!.ToLowerInvariant(), Is.EqualTo("post"));
        var payload = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", form.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!),
            new("reviewed", "true"),
        };
        if (acknowledged is not null) payload.Add(new("acknowledged", acknowledged));

        var response = await client.PostAsync(form.GetAttribute("action"), new FormUrlEncodedContent(payload));
        response.EnsureSuccessStatusCode();
        var result = new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
        Assert.That(result.QuerySelectorAll("#cuts > li"), Has.Exactly(1).Items);
        Assert.That(result.QuerySelector(".runtime")!.TextContent, Does.Contain("01:06.3"));
        var makeVideo = result.QuerySelector("a#make-video");
        if (acknowledged is null)
        {
            Assert.That(result.Body!.TextContent, Does.Contain("Keep or review remaining suggestions before approving."));
            Assert.That(makeVideo, Is.Null);
        }
        else
        {
            Assert.That(makeVideo, Is.Not.Null);
            var export = new HtmlParser().ParseDocument(await client.GetStringAsync(makeVideo.GetAttribute("href")));
            Assert.That(export.QuerySelector(".runtime")!.TextContent, Does.Contain("01:06.3"));
            Assert.That(export.QuerySelector("a[download]"), Is.Not.Null);
        }
    }

    [Test]
    public async Task Missing_ffmpeg_has_a_real_recovery_link()
    {
        var page = await Load("/preview/setup?state=missing");

        Assert.That(page.QuerySelector("main a[href='https://ffmpeg.org/download.html']"), Is.Not.Null);
        Assert.That(page.QuerySelector("main button:disabled"), Is.Null);
    }

    [TestCase("missing", "A local processing dependency is unavailable. Check setup.")]
    [TestCase("no-model", "Download the model")]
    [TestCase("manual", "manual review still works")]
    public async Task Setup_names_each_missing_piece(string state, string text)
    {
        var page = await Load($"/preview/setup?state={state}");

        Assert.That(page.Body!.TextContent, Does.Contain(text));
    }

    [TestCase("/preview/source")]
    [TestCase("/preview/plan")]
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
        using var app = new TestApp(environment: "Development");
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!;
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Does.StartWith("/Account/SignIn"));
    }

    [Test]
    public async Task The_sign_in_page_keeps_its_stylesheet()
    {
        using var app = new TestApp(environment: "Development");
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/css/site.css");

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
