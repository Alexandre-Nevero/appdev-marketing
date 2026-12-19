using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Hosting;

namespace RoughCut.Web.Tests;

// /privacy: public in every mode, linked from the landing page, and worded for how Cutlist is running (a hosted page
// never promises "No upload" or "on this computer", a local one never mentions the Cutlist server).
public sealed class PrivacyPageTests
{
    static TestApp App(bool hosted) => new(environment: "Production",
        services: hosted ? s => s.Configure<NetworkOptions>(o => o.LoopbackOnly = false) : null);

    static HttpClient Anonymous(TestApp app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [TestCase(false)]
    [TestCase(true)]
    public async Task The_privacy_page_is_public_and_matches_how_Cutlist_runs(bool hosted)
    {
        using var app = App(hosted);
        using var response = await Anonymous(app).GetAsync("/privacy");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        var page = new HtmlParser().ParseDocument(html);
        Assert.That(page.QuerySelector("main h1")?.TextContent, Is.EqualTo("Privacy Policy"));
        Assert.That(page.QuerySelectorAll(".pp-doc section h2").Select(h => h.TextContent),
            Is.SupersetOf(new[] { "Where your video is processed", "Cookies", "Deleting your data", "Who makes Cutlist" }));
        // The footer leads back to the landing page's sections, and Privacy to this page.
        Assert.That(page.QuerySelector("footer a[href='/#steps']"), Is.Not.Null);
        Assert.That(page.QuerySelector("footer a[href='/privacy']"), Is.Not.Null);

        if (hosted)
        {
            Assert.That(html, Does.Contain("sent over an encrypted connection (HTTPS) to the Cutlist server"));
            Assert.That(html, Does.Not.Contain("No upload"));
            Assert.That(html, Does.Not.Contain("on this computer"));
        }
        else
        {
            Assert.That(html, Does.Contain("Your video is never uploaded"));
            Assert.That(html, Does.Not.Contain("Cutlist server"));
        }
    }

    [Test]
    public async Task The_landing_page_links_to_the_privacy_page()
    {
        using var app = App(hosted: false);
        var page = new HtmlParser().ParseDocument(await Anonymous(app).GetStringAsync("/"));

        Assert.That(page.QuerySelector("footer a[href='/privacy']")?.TextContent, Is.EqualTo("Privacy"));
        Assert.That(page.QuerySelector("#privacy a[href='/privacy']"), Is.Not.Null);
    }
}
