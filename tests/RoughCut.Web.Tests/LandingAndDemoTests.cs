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
    public async Task The_landing_page_is_public_and_carries_the_live_take_deck(string environment)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await Page(response);
        Assert.NotNull(page.QuerySelector("[data-practice]"));
        Assert.NotNull(page.QuerySelector("[data-practice-choice='1']"));
        Assert.NotNull(page.QuerySelector("[data-practice-choice='2']"));
        Assert.NotNull(page.QuerySelector("[data-practice-choice='both']"));
        Assert.Equal("09:12.0", page.QuerySelector("[data-practice-time]")!.TextContent.Trim());
        Assert.NotNull(page.QuerySelector("a[href='/demo']"));
        Assert.NotNull(page.QuerySelector($"a[href='{SignIn}']"));
        Assert.NotNull(page.QuerySelector("link[href*='d5-landing.css']"));
    }

    [Theory]
    [InlineData("Development", "/demo", "Review suggestions", "Sample project.")]
    [InlineData("Development", "/demo/plan", "Check your cut", "Sample project.")]
    [InlineData("Development", "/demo/export", "Download your video", "Sample project.")]
    [InlineData("Production", "/demo", "Review suggestions", "Sample project.")]
    [InlineData("Production", "/demo/plan", "Check your cut", "Sample project.")]
    [InlineData("Production", "/demo/export", "Download your video", "Sample project.")]
    public async Task The_sample_flow_opens_without_sign_in_in_every_environment(string environment, string path,
        string heading, string note)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await Page(response);
        Assert.Contains(heading, page.Body!.TextContent);
        Assert.Contains(note, page.Body.TextContent);
        Assert.DoesNotContain("/preview/", page.QuerySelectorAll("a[href]").Select(a => a.GetAttribute("href")!));
        Assert.Null(page.QuerySelector("form[action^='/Projects']"));
    }

    [Fact]
    public async Task The_sample_download_offers_the_way_to_real_footage()
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync("/demo/export");

        var page = await Page(response);
        var wayIn = page.QuerySelector($".d5-exp-cta a[href='{SignIn}']");
        Assert.NotNull(wayIn);
        Assert.Contains("Use my own footage", wayIn.TextContent);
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
        const string choices = "d1=kept&d2=kept&d3=kept&d4=kept";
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
        Assert.Equal("approved", approved.QuerySelector(".plan-tag")!.TextContent.Trim());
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
