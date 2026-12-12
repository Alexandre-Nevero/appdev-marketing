using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

public sealed class ScreenTests(SignedInApp dev) : IClassFixture<SignedInApp>
{
    [Fact]
    public async Task Source_review_opens_the_first_undecided_suggestion_with_playback_and_choices_together()
    {
        var page = await Load("/preview/source");

        var card = Assert.Single(page.QuerySelectorAll("article[data-detail]:not([hidden])"));
        Assert.Contains("Take 2 leaves out the name Artemis II", card.TextContent);
        Assert.Contains("Play take 1", card.TextContent);
        Assert.Contains("Use take 2", card.TextContent);
        Assert.Contains("Keep both", card.TextContent);
        Assert.Empty(page.QuerySelectorAll("nav[aria-label='Editing steps'] a[href^='/preview/export']"));
    }

    [Fact]
    public async Task Review_timeline_names_each_cue_and_shows_both_endpoints()
    {
        var page = await Load("/demo/source?d1=pending&d2=removed");
        var cues = page.QuerySelectorAll(".strip-wrap button[data-cue]");
        Assert.Equal(3, cues.Length);
        Assert.All(cues, c => Assert.Equal("button", c.GetAttribute("type")));
        Assert.Contains("Take 1", cues[0].TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Take 2", cues[1].TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Quiet section", cues[2].TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("To decide", cues[0].TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("To decide", cues[1].TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Removed", cues[2].TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("1", cues[0].GetAttribute("data-take"));
        Assert.Equal("2", cues[1].GetAttribute("data-take"));
        Assert.Equal("1", cues[0].GetAttribute("data-s"));
        Assert.Equal("1", cues[1].GetAttribute("data-s"));
        Assert.Equal("2", cues[2].GetAttribute("data-s"));
        var ruler = page.QuerySelectorAll(".strip-wrap .ruler span");
        Assert.Equal("00:00", ruler[0].TextContent.Trim());
        Assert.Equal("01:09.8", ruler[ruler.Length - 1].TextContent.Trim());
    }

    [Fact]
    public async Task Suggestions_pair_each_icon_with_its_type_decision_and_recording_time()
    {
        var page = await Load("/demo/source?d1=pending&d2=removed");
        var rows = page.QuerySelectorAll("#suggestions button");
        Assert.Equal(2, rows.Length);
        Assert.Equal("Retake", rows[0].QuerySelector(".d5r-item-kind")?.TextContent);
        Assert.Equal("To decide", rows[0].QuerySelector("[data-word]")?.TextContent);
        Assert.Equal("Quiet section", rows[1].QuerySelector(".d5r-item-kind")?.TextContent);
        Assert.Equal("Removed", rows[1].QuerySelector("[data-word]")?.TextContent);
        foreach (var row in rows)
        {
            Assert.NotNull(row.QuerySelector("svg[aria-hidden=true] use"));
            var detail = page.QuerySelector($"[data-detail='{row.GetAttribute("data-select")}'] .d5r-more-time");
            Assert.Contains(row.QuerySelector(".d5r-item-tc")!.TextContent, detail!.TextContent);
        }
        Assert.Equal("Keep remaining (1)", page.QuerySelector("[data-keep-rest]")?.TextContent.Trim());
        var tools = page.QuerySelectorAll(".d5r-drawer > summary");
        Assert.Equal(["Timeline", "Transcript"], tools.Select(t => t.TextContent.Trim()));
        Assert.All(tools, t => Assert.NotNull(t.QuerySelector("svg[aria-hidden=true]")));
        // One drawer open at a time, and the transcript scrolls in its own labelled box a keyboard can reach.
        Assert.All(page.QuerySelectorAll(".d5r-drawer"), d => Assert.Equal("review-drawers", d.GetAttribute("name")));
        var transcript = page.QuerySelector(".d5r-drawer ol.transcript");
        Assert.Equal("0", transcript?.GetAttribute("tabindex"));
        Assert.False(string.IsNullOrWhiteSpace(transcript?.GetAttribute("aria-label")));
    }

    [Fact]
    public async Task Finished_suggestions_still_show_the_decisions_without_a_bulk_action()
    {
        var page = await Load("/demo/source?d1=t2&d2=kept");
        Assert.Equal(["Using take 2", "Kept"], page.QuerySelectorAll("#suggestions [data-word]").Select(t => t.TextContent));
        Assert.Null(page.QuerySelector("[data-keep-rest]:not([hidden])"));
    }

    [Fact]
    public async Task Source_review_without_a_transcript_says_so_and_keeps_manual_review()
    {
        var page = await Load("/preview/source?state=asr-failed");

        Assert.Contains("No usable transcript", page.Body!.TextContent);
        Assert.Contains("A local processing dependency is unavailable. Check setup.", page.Body.TextContent);
        Assert.Single(page.QuerySelectorAll("#suggestions > li"));
        Assert.NotNull(page.QuerySelector("main a[href='/preview/setup']"));
    }

    [Fact]
    public async Task Source_review_with_no_suggestions_keeps_everything()
    {
        var page = await Load("/preview/source?state=no-suggestions");

        Assert.Empty(page.QuerySelectorAll("#suggestions > li"));
        Assert.Contains("keeps the whole recording", page.Body!.TextContent);
    }

    [Fact]
    public async Task Cut_plan_refuses_approval_while_suggestions_are_pending()
    {
        var page = await Load("/preview/plan");

        Assert.Contains("Keep or review remaining suggestions before approving.", page.Body!.TextContent);
        Assert.True(page.QuerySelector("[data-approve]")!.HasAttribute("disabled"));
    }

    [Fact]
    public async Task Cut_plan_shows_the_planned_runtime_once_every_suggestion_is_decided()
    {
        var page = await Load("/preview/plan?d1=t2&d2=removed");

        Assert.Contains("01:09.8", page.QuerySelector(".runtime")!.TextContent);
        Assert.Contains("00:59.5", page.QuerySelector(".runtime")!.TextContent);
        Assert.Equal(2, page.QuerySelectorAll("#cuts > li").Length);
        Assert.False(page.QuerySelector("[data-approve]")!.HasAttribute("disabled"));
    }

    [Fact]
    public async Task A_revoked_approval_is_shown_as_revoked_with_its_reason()
    {
        var page = await Load("/preview/plan?state=stale");

        Assert.Contains("revoked", page.QuerySelector(".plan-tag")!.TextContent);
        Assert.Contains("Suggestion 2 changed after plan 7 was approved.", page.Body!.TextContent);
    }

    [Theory]
    [InlineData("failed", "Processing did not finish. No new completed export is available.")]
    [InlineData("cleanup", "Access is blocked, but cleanup is not finished. Retry cleanup.")]
    [InlineData("stale", "superseded")]
    public async Task Export_states_use_the_FRD_wording(string state, string text)
    {
        var page = await Load($"/preview/export?state={state}");

        Assert.Contains(text, page.Body!.TextContent);
        Assert.Null(page.QuerySelector("a[download]"));
    }

    [Fact]
    public async Task A_finished_sample_export_offers_the_download_without_claiming_a_package()
    {
        // The sample has no export package; the live package listing is checked end to end.
        var page = await Load("/preview/export?state=ready");

        Assert.Null(page.QuerySelector("#package"));
        Assert.NotNull(page.QuerySelector("a[download]"));
    }

    [Fact]
    public async Task Download_is_not_offered_for_a_draft()
    {
        var page = await Load("/preview/export");

        Assert.Null(page.QuerySelector("a[download]"));
        Assert.Contains("Approve your cut", page.Body!.TextContent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1")]
    public async Task Approval_requires_the_flagged_removal_acknowledgement_and_preserves_the_reviewed_cut(string? acknowledged)
    {
        var client = dev.Client;
        const string choices = "d1=t1&d2=kept";
        var draft = new HtmlParser().ParseDocument(await client.GetStringAsync($"/preview/plan?{choices}"));
        var form = draft.QuerySelector("form[data-approve-form]")!;
        Assert.Equal("post", form.GetAttribute("method")!.ToLowerInvariant());
        var payload = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", form.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!),
            new("reviewed", "true"),
        };
        if (acknowledged is not null) payload.Add(new("acknowledged", acknowledged));

        var response = await client.PostAsync(form.GetAttribute("action"), new FormUrlEncodedContent(payload));
        response.EnsureSuccessStatusCode();
        var result = new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
        Assert.Single(result.QuerySelectorAll("#cuts > li"));
        Assert.Contains("01:06.3", result.QuerySelector(".runtime")!.TextContent);
        var makeVideo = result.QuerySelector("a#make-video");
        if (acknowledged is null)
        {
            Assert.Contains("Keep or review remaining suggestions before approving.", result.Body!.TextContent);
            Assert.Null(makeVideo);
        }
        else
        {
            Assert.NotNull(makeVideo);
            var export = new HtmlParser().ParseDocument(await client.GetStringAsync(makeVideo.GetAttribute("href")));
            Assert.Contains("01:06.3", export.QuerySelector(".runtime")!.TextContent);
            Assert.NotNull(export.QuerySelector("a[download]"));
        }
    }

    [Fact]
    public async Task Missing_ffmpeg_has_a_real_recovery_link()
    {
        var page = await Load("/preview/setup?state=missing");

        Assert.NotNull(page.QuerySelector("main a[href='https://ffmpeg.org/download.html']"));
        Assert.Null(page.QuerySelector("main button:disabled"));
    }

    [Theory]
    [InlineData("missing", "A local processing dependency is unavailable. Check setup.")]
    [InlineData("no-model", "Download the model")]
    [InlineData("manual", "manual review still works")]
    public async Task Setup_names_each_missing_piece(string state, string text)
    {
        var page = await Load($"/preview/setup?state={state}");

        Assert.Contains(text, page.Body!.TextContent);
    }

    [Theory]
    [InlineData("/preview/source")]
    [InlineData("/preview/plan")]
    [InlineData("/preview/export")]
    [InlineData("/preview/setup")]
    public async Task Previews_are_not_served_outside_development(string path)
    {
        using var app = new TestApp(environment: "Production");
        await app.CreateOwnerAsync(SignedInApp.Email, SignedInApp.Password);
        var client = await app.SignedInClientAsync(SignedInApp.Email, SignedInApp.Password);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("/Setup")]
    [InlineData("/Home/Error")]
    [InlineData("/preview/source")]
    [InlineData("/_design-sandbox")]
    public async Task Pages_need_sign_in_by_default(string path)
    {
        using var app = new TestApp(environment: "Development");
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.StartsWith("/Account/SignIn", location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString);
    }

    [Fact]
    public async Task The_sign_in_page_keeps_its_stylesheet()
    {
        using var app = new TestApp(environment: "Development");
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/css/site.css");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Setup_shows_the_real_tool_checks_for_the_owner()
    {
        var page = new HtmlParser().ParseDocument(await dev.Client.GetStringAsync("/Setup"));

        var text = page.Body!.TextContent;
        Assert.Contains("FFmpeg", text);
        Assert.Contains("whisper.cpp", text);
        Assert.Contains("Speech model", text);
        Assert.Contains(SignedInApp.Email, text);
        Assert.NotNull(page.QuerySelector("nav[aria-label='Main'] a[href='/Setup'][aria-current='page']"));
    }

    async Task<IDocument> Load(string path)
    {
        var response = await dev.Client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }
}
