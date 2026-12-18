using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Hosting;

namespace RoughCut.Web.Tests;

// The landing page's two recording sections: the feature showcase (tabs over one stage) and How it works (a side list).
// Both play screen recordings of the real app that ship with it, in the take that matches how Cutlist is running.
public sealed class LandingShowcaseTests
{
    static async Task<(IHtmlDocument Page, HttpClient Client, TestApp App)> Landing(bool hosted)
    {
        var app = new TestApp(environment: "Production",
            services: hosted ? s => s.Configure<NetworkOptions>(o => o.LoopbackOnly = false) : null);
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/"));
        return (page, client, app);
    }

    static async Task ExpectServed(HttpClient client, string url, string type)
    {
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
        Assert.That(head.StatusCode, Is.EqualTo(HttpStatusCode.OK), url);
        Assert.That(head.Content.Headers.ContentType?.MediaType, Is.EqualTo(type), url);
    }

    [Test]
    public async Task The_feature_showcase_is_an_accessible_tab_set_with_the_first_tab_chosen()
    {
        var (page, client, app) = await Landing(hosted: false);
        using (app) using (client)
        {
            var section = page.QuerySelector("section#features")!;
            Assert.That(section.QuerySelector("h2")!.TextContent, Is.EqualTo("An editor built around your decisions"));
            var tabs = section.QuerySelectorAll("[role='tablist'] [role='tab']");
            Assert.That(tabs.Select(t => t.QuerySelector(".sc-tab-title")!.TextContent),
                Is.EqualTo(["Repeated takes", "Long pauses", "Extra footage", "Final cut preview"]));
            Assert.That(tabs.Select(t => t.GetAttribute("aria-selected")), Is.EqualTo(["true", "false", "false", "false"]));
            Assert.That(tabs.Select(t => t.GetAttribute("tabindex")), Is.EqualTo(["0", "-1", "-1", "-1"]));

            foreach (var tab in tabs)
            {
                var panel = page.GetElementById(tab.GetAttribute("aria-controls")!)!;
                Assert.That(panel.GetAttribute("role"), Is.EqualTo("tabpanel"));
                Assert.That(panel.GetAttribute("aria-labelledby"), Is.EqualTo(tab.Id));
                var chosen = tab.GetAttribute("aria-selected") == "true";
                Assert.That(panel.GetAttribute("data-active"), Is.EqualTo(chosen ? "true" : "false"));
                Assert.That(panel.HasAttribute("inert"), Is.EqualTo(!chosen), "only the chosen panel is reachable");
            }
            Assert.That(section.QuerySelector(".sc-foot a")!.GetAttribute("href"), Is.EqualTo("/demo/podcast"));
        }
    }

    [Test]
    public async Task How_it_works_lists_the_four_steps_beside_their_recordings()
    {
        var (page, client, app) = await Landing(hosted: false);
        using (app) using (client)
        {
            var items = page.QuerySelectorAll("#steps [data-sl-item]");
            Assert.That(items.Select(i => i.QuerySelector("h3")!.TextContent.Trim()), Is.EqualTo(["1 Upload", "2 Review", "3 Approve", "4 Export"]));
            Assert.That(items.Select(i => i.GetAttribute("data-active")), Is.EqualTo(["true", "false", "false", "false"]));
            Assert.That(items.Select(i => i.QuerySelector("button")!.GetAttribute("aria-pressed")), Is.EqualTo(["true", "false", "false", "false"]));
            foreach (var item in items)
                Assert.That(page.QuerySelector($"#sl-media [data-sl-slide='{item.GetAttribute("data-sl-item")}'] video"), Is.Not.Null);
        }
    }

    // Every recording loads only when chosen (no src, preload none), is muted for autoplay, has a poster and a
    // description, and is served by the app itself. Local Cutlist shows the local takes, a hosted one the hosted takes,
    // so a clip never says where your video goes differently from the page around it.
    [TestCase(false, "")]
    [TestCase(true, "-hosted")]
    public async Task Each_recording_is_lazy_described_served_and_in_the_matching_take(bool hosted, string take)
    {
        var (page, client, app) = await Landing(hosted);
        using (app) using (client)
        {
            var videos = page.QuerySelectorAll("#features video, #steps video");
            Assert.That(videos, Has.Length.EqualTo(8));
            foreach (var video in videos)
            {
                Assert.That(video.GetAttribute("src"), Is.Null);
                Assert.That(video.GetAttribute("preload"), Is.EqualTo("none"));
                Assert.That(video.HasAttribute("muted") && video.HasAttribute("playsinline") && video.HasAttribute("loop"), Is.True);
                Assert.That(video.GetAttribute("aria-label"), Does.StartWith("Recording of the Cutlist"));
                var clip = video.GetAttribute("data-src")!;
                var poster = video.GetAttribute("poster")!;
                Assert.That(clip, Does.Match($@"^/media/landing/(features|steps)/[a-z]+{take}\.mp4$"));
                Assert.That(poster, Is.EqualTo(clip[..^4] + ".webp"));
                await ExpectServed(client, clip, "video/mp4");
                await ExpectServed(client, poster, "image/webp");
            }
        }
    }

    // Signed in, the landing page stays the public page with its top bar (not squeezed beside the app's sidebar), and
    // the top bar leads back to your projects instead of to sign-in.
    [Test]
    public async Task Signed_in_the_landing_page_keeps_its_top_bar_and_leads_to_your_projects()
    {
        using var app = new TestApp(environment: "Production");
        await app.CreateOwnerAsync("owner", "Correct-horse-9");
        using var client = await app.SignedInClientAsync("owner", "Correct-horse-9");
        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/"));

        Assert.That(page.QuerySelector("aside.rail"), Is.Null);
        Assert.That(page.Body!.ClassList.Contains("has-rail"), Is.False);
        var top = page.QuerySelector("header.site-top")!;
        Assert.That(top.QuerySelectorAll(".site-top-end a").Select(a => (a.GetAttribute("href"), a.TextContent.Trim())),
            Is.EqualTo(new[] { ("/Projects", "Projects"), ("/Projects/New", "Upload a video") }));
        Assert.That(top.QuerySelector("a[href='/Account/SignIn']"), Is.Null);
        Assert.That(page.QuerySelector("#features"), Is.Not.Null);

        // The app's own pages keep the sidebar.
        var projects = new HtmlParser().ParseDocument(await client.GetStringAsync("/Projects"));
        Assert.That(projects.QuerySelector("aside.rail"), Is.Not.Null);
    }

    [Test]
    public async Task Section_headings_keep_their_words_inside_the_highlight()
    {
        var (page, client, app) = await Landing(hosted: false);
        using (app) using (client)
        {
            Assert.That(page.QuerySelectorAll("h2 .lp-hl").Select(h => h.TextContent),
                Is.EquivalentTo(new[] { "can do.", "your decisions", "works" }));
            Assert.That(page.QuerySelector("#steps h2")!.TextContent, Is.EqualTo("How it works"));
        }
    }
}
