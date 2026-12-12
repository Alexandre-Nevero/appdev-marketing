using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

// Phase 3: the public landing page at / and the anonymous /demo sample flow, in every environment.
// Everything else stays owner-only, including the real project screens and their sample previews.
public sealed class LandingAndDemoTests
{
    const string SignIn = "/Account/SignIn";

    static HttpClient Anonymous(TestApp app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static async Task<IHtmlDocument> Page(HttpResponseMessage response) =>
        new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

    [TestCase("Development")]
    [TestCase("Production")]
    public async Task The_landing_page_is_public_and_carries_the_dimension_chrome(string environment)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync("/");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("section[data-dim]"), Is.Not.Null);
        Assert.That(page.QuerySelector("a[href='/demo']"), Is.Not.Null);
        Assert.That(page.QuerySelector($"a[href='{SignIn}']"), Is.Not.Null);
        Assert.That(page.QuerySelector($"nav[aria-label='Main'] a[href='{SignIn}']"), Is.Not.Null);
        Assert.That(page.QuerySelector("link[href*='dimension.css']"), Is.Not.Null);
        Assert.That(page.QuerySelector("link[href*='dimension-site.css']"), Is.Not.Null);
        Assert.That(page.Body!.TextContent, Does.Contain("NASA does not endorse Cutlist"));
    }

    [TestCase("Development", "/demo", "Sample video", "Sample project.")]
    [TestCase("Development", "/demo/source", "Review suggestions", "Sample project.")]
    [TestCase("Development", "/demo/plan", "Check your cut", "Sample project.")]
    [TestCase("Development", "/demo/export", "Your sample cut is ready", "Sample project.")]
    [TestCase("Production", "/demo", "Sample video", "Sample project.")]
    [TestCase("Production", "/demo/source", "Review suggestions", "Sample project.")]
    [TestCase("Production", "/demo/plan", "Check your cut", "Sample project.")]
    [TestCase("Production", "/demo/export", "Your sample cut is ready", "Sample project.")]
    public async Task The_sample_flow_opens_without_sign_in_in_every_environment(string environment, string path,
        string heading, string note)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("main h1")?.TextContent.Trim(), Is.EqualTo(heading));
        Assert.That(page.Body!.TextContent, Does.Contain(note));
        Expect.None(page.QuerySelectorAll("a[href]"), link =>
            link.GetAttribute("href")!.StartsWith("/preview/", StringComparison.Ordinal));
        Assert.That(page.QuerySelector("form[action^='/Projects']"), Is.Null);
    }

    [Test]
    public async Task Landing_copy_says_cutlist_finds_and_names_the_sample_and_the_sign_in()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/"));

        // BR-001: nothing on the page may say Cutlist removes anything by itself.
        Assert.That(page.QuerySelector("meta[name='description']")!.GetAttribute("content"), Does.Not.Contain("removes").IgnoreCase);
        Assert.That(page.Body!.TextContent, Does.Not.Contain("removes").IgnoreCase);
        Assert.That(page.QuerySelector(".dim-title-local")?.TextContent, Does.Contain("The clips shown are NASA sample footage."));
        Expect.Each(page.QuerySelectorAll($"a[href='{SignIn}']").Where(a => a.TextContent.Contains("own video")), a => Assert.That(a.TextContent.Trim(), Is.EqualTo("Sign in to use your own video")));
        Assert.That(page.QuerySelector(".dim-cardfab")?.TextContent.Trim(), Is.EqualTo("Replay or share"));
        Assert.That(page.QuerySelector(".v2-theme")?.GetAttribute("role"), Is.EqualTo("toolbar"));
        // "How it works" is the reel's one escape; the hidden skip link that repeated it is gone.
        Assert.That(page.QuerySelector(".dim-jump"), Is.Null);
    }

    [Test]
    public async Task Landing_sample_links_open_the_loaded_video_before_review()
    {
        using var app = new TestApp(environment: "Production");
        using var client = Anonymous(app);
        using var landingResponse = await client.GetAsync("/");
        var landing = await Page(landingResponse);
        foreach (var label in new[] { "Sample", "Try the sample" })
        {
            var links = landing.QuerySelectorAll("a[href]").Where(link => link.TextContent.Trim() == label).ToArray();
            Assert.That(links, Is.Not.Empty);
            Expect.Each(links, link => Assert.That(link.GetAttribute("href"), Is.EqualTo("/demo")));
        }

        using var entryResponse = await client.GetAsync("/demo");
        var entry = await Page(entryResponse);
        Assert.That(entry.QuerySelector("[aria-current='step']")?.TextContent, Does.Contain("Add video"));
        Assert.That(entry.QuerySelector("main video")?.GetAttribute("src"), Is.EqualTo("/media/sample/sample.mp4"));
        Assert.That(entry.QuerySelector("input[type='file']"), Is.Null);

        var next = entry.QuerySelector("main a[href^='/demo/source']");
        Assert.That(next, Is.Not.Null);
        Assert.That(entry.QuerySelector(".steps a[href^='/demo/source']"), Is.Not.Null);
        Assert.That(entry.QuerySelector($"main a[href='{SignIn}']"), Is.Not.Null);
        using var reviewResponse = await client.GetAsync(next.GetAttribute("href"));
        var review = await Page(reviewResponse);
        Assert.That(review.QuerySelector("main h1")?.TextContent.Trim(), Is.EqualTo("Review suggestions"));
        Assert.That(review.QuerySelector(".steps a[href='/demo']")?.TextContent, Does.Contain("Add video"));
        // Only "Your cut" carries the hook the review script uses to open or close it; any other
        // step carrying it would be the one the script locks.
        var planStep = Expect.Single(review.QuerySelectorAll(".steps #plan-step"));
        Assert.That(planStep.TextContent, Does.Contain("Your cut"));
        Assert.That(review.QuerySelectorAll(".steps [data-plan-step]"), Is.Empty);
    }

    [Test]
    public async Task The_sample_download_offers_the_way_to_real_footage()
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync("/demo/export");

        var page = await Page(response);
        var wayIn = page.QuerySelector($".d5-exp-cta a[href='{SignIn}']");
        Assert.That(wayIn, Is.Not.Null);
        Assert.That(wayIn.TextContent, Does.Contain("Use my own video"));
        Assert.That(page.QuerySelector($"nav[aria-label='Main'] a[href='{SignIn}']"), Is.Not.Null);
    }

    [Test]
    public async Task Sample_approval_refuses_a_post_without_the_antiforgery_token()
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);

        var response = await client.PostAsync("/demo/plan", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["reviewed"] = "true" }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Sample_approval_redirects_to_the_approved_sample_plan()
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);
        const string choices = "d1=kept&d2=kept";
        var draft = await Page(await client.GetAsync($"/demo/plan?{choices}"));
        var form = draft.QuerySelector("form[data-approve-form]")!;
        Assert.That(form, Is.Not.Null);

        var response = await client.PostAsync(form.GetAttribute("action"), new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = form.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!,
                ["reviewed"] = "true",
            }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!.IsAbsoluteUri
            ? response.Headers.Location.PathAndQuery : response.Headers.Location.OriginalString;
        Assert.That(location, Does.StartWith("/demo/plan"));
        Assert.That(location, Does.Contain("state=approved"));

        var approved = await Page(await client.GetAsync(location));
        Assert.That(approved.QuerySelector(".plan-tag")!.TextContent.Trim(), Is.EqualTo("Approved"));
        Assert.That(approved.QuerySelector("a#make-video"), Is.Not.Null);
    }

    [TestCase("/Projects")]
    [TestCase("/Setup")]
    [TestCase("/Projects/{0}/Review")]
    [TestCase("/Projects/{0}/Plan")]
    [TestCase("/Projects/{0}/Export")]
    public async Task The_real_workspace_still_needs_sign_in(string path)
    {
        using var app = new TestApp(environment: "Development");
        var response = await Anonymous(app).GetAsync(string.Format(path, Guid.NewGuid()));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!;
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Does.StartWith(SignIn));
    }
}
