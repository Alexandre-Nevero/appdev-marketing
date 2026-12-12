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

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task The_landing_page_is_public_and_carries_the_dimension_chrome(string environment)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await Page(response);
        Assert.NotNull(page.QuerySelector("section[data-dim]"));
        Assert.NotNull(page.QuerySelector("a[href='/demo']"));
        Assert.NotNull(page.QuerySelector($"a[href='{SignIn}']"));
        Assert.NotNull(page.QuerySelector($"nav[aria-label='Main'] a[href='{SignIn}']"));
        Assert.NotNull(page.QuerySelector("link[href*='dimension.css']"));
        Assert.NotNull(page.QuerySelector("link[href*='dimension-site.css']"));
        Assert.Contains("NASA does not endorse Cutlist", page.Body!.TextContent);
    }

    [Theory]
    [InlineData("Development", "/demo", "Sample video", "Sample project.")]
    [InlineData("Development", "/demo/source", "Review suggestions", "Sample project.")]
    [InlineData("Development", "/demo/plan", "Check your cut", "Sample project.")]
    [InlineData("Development", "/demo/export", "Your sample cut is ready", "Sample project.")]
    [InlineData("Production", "/demo", "Sample video", "Sample project.")]
    [InlineData("Production", "/demo/source", "Review suggestions", "Sample project.")]
    [InlineData("Production", "/demo/plan", "Check your cut", "Sample project.")]
    [InlineData("Production", "/demo/export", "Your sample cut is ready", "Sample project.")]
    public async Task The_sample_flow_opens_without_sign_in_in_every_environment(string environment, string path,
        string heading, string note)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await Page(response);
        Assert.Equal(heading, page.QuerySelector("main h1")?.TextContent.Trim());
        Assert.Contains(note, page.Body!.TextContent);
        Assert.DoesNotContain(page.QuerySelectorAll("a[href]"), link =>
            link.GetAttribute("href")!.StartsWith("/preview/", StringComparison.Ordinal));
        Assert.Null(page.QuerySelector("form[action^='/Projects']"));
    }

    [Fact]
    public async Task Landing_copy_says_cutlist_finds_and_names_the_sample_and_the_sign_in()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/"));

        // BR-001: nothing on the page may say Cutlist removes anything by itself.
        Assert.DoesNotContain("removes", page.QuerySelector("meta[name='description']")!.GetAttribute("content"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("removes", page.Body!.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("The clips shown are NASA sample footage.", page.QuerySelector(".dim-title-local")?.TextContent);
        Assert.All(page.QuerySelectorAll($"a[href='{SignIn}']").Where(a => a.TextContent.Contains("own video")),
            a => Assert.Equal("Sign in to use your own video", a.TextContent.Trim()));
        Assert.Equal("Replay or share", page.QuerySelector(".dim-cardfab")?.TextContent.Trim());
        Assert.Equal("toolbar", page.QuerySelector(".v2-theme")?.GetAttribute("role"));
        // "How it works" is the reel's one escape; the hidden skip link that repeated it is gone.
        Assert.Null(page.QuerySelector(".dim-jump"));
    }

    [Fact]
    public async Task Landing_sample_links_open_the_loaded_video_before_review()
    {
        using var app = new TestApp(environment: "Production");
        using var client = Anonymous(app);
        using var landingResponse = await client.GetAsync("/");
        var landing = await Page(landingResponse);
        foreach (var label in new[] { "Sample", "Try the sample" })
        {
            var links = landing.QuerySelectorAll("a[href]").Where(link => link.TextContent.Trim() == label).ToArray();
            Assert.NotEmpty(links);
            Assert.All(links, link => Assert.Equal("/demo", link.GetAttribute("href")));
        }

        using var entryResponse = await client.GetAsync("/demo");
        var entry = await Page(entryResponse);
        Assert.Contains("Add video", entry.QuerySelector("[aria-current='step']")?.TextContent);
        Assert.Equal("/media/sample/sample.mp4", entry.QuerySelector("main video")?.GetAttribute("src"));
        Assert.Null(entry.QuerySelector("input[type='file']"));

        var next = entry.QuerySelector("main a[href^='/demo/source']");
        Assert.NotNull(next);
        Assert.NotNull(entry.QuerySelector(".steps a[href^='/demo/source']"));
        Assert.NotNull(entry.QuerySelector($"main a[href='{SignIn}']"));
        using var reviewResponse = await client.GetAsync(next.GetAttribute("href"));
        var review = await Page(reviewResponse);
        Assert.Equal("Review suggestions", review.QuerySelector("main h1")?.TextContent.Trim());
        Assert.Contains("Add video", review.QuerySelector(".steps a[href='/demo']")?.TextContent);
        // Only "Your cut" carries the hook the review script uses to open or close it; any other
        // step carrying it would be the one the script locks.
        var planStep = Assert.Single(review.QuerySelectorAll(".steps #plan-step"));
        Assert.Contains("Your cut", planStep.TextContent);
        Assert.Empty(review.QuerySelectorAll(".steps [data-plan-step]"));
    }

    [Fact]
    public async Task The_sample_download_offers_the_way_to_real_footage()
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync("/demo/export");

        var page = await Page(response);
        var wayIn = page.QuerySelector($".d5-exp-cta a[href='{SignIn}']");
        Assert.NotNull(wayIn);
        Assert.Contains("Use my own video", wayIn.TextContent);
        Assert.NotNull(page.QuerySelector($"nav[aria-label='Main'] a[href='{SignIn}']"));
    }

    [Fact]
    public async Task Sample_approval_refuses_a_post_without_the_antiforgery_token()
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);

        var response = await client.PostAsync("/demo/plan", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["reviewed"] = "true" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Sample_approval_redirects_to_the_approved_sample_plan()
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);
        const string choices = "d1=kept&d2=kept";
        var draft = await Page(await client.GetAsync($"/demo/plan?{choices}"));
        var form = draft.QuerySelector("form[data-approve-form]")!;
        Assert.NotNull(form);

        var response = await client.PostAsync(form.GetAttribute("action"), new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = form.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!,
                ["reviewed"] = "true",
            }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.IsAbsoluteUri
            ? response.Headers.Location.PathAndQuery : response.Headers.Location.OriginalString;
        Assert.StartsWith("/demo/plan", location);
        Assert.Contains("state=approved", location);

        var approved = await Page(await client.GetAsync(location));
        Assert.Equal("Approved", approved.QuerySelector(".plan-tag")!.TextContent.Trim());
        Assert.NotNull(approved.QuerySelector("a#make-video"));
    }

    [Theory]
    [InlineData("/Projects")]
    [InlineData("/Setup")]
    [InlineData("/Projects/{0}/Review")]
    [InlineData("/Projects/{0}/Plan")]
    [InlineData("/Projects/{0}/Export")]
    public async Task The_real_workspace_still_needs_sign_in(string path)
    {
        using var app = new TestApp(environment: "Development");
        var response = await Anonymous(app).GetAsync(string.Format(path, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.StartsWith(SignIn, location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString);
    }
}
