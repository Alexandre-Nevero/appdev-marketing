using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

public sealed class SandboxTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    public static TheoryData<string> Mockups => new()
    {
        "/_design-sandbox",
        "/_design-sandbox/d1/first", "/_design-sandbox/d1/review", "/_design-sandbox/d1/approve",
        "/_design-sandbox/d2/first", "/_design-sandbox/d2/review", "/_design-sandbox/d2/approve",
        "/_design-sandbox/d3/first", "/_design-sandbox/d3/review", "/_design-sandbox/d3/approve",
        "/_design-sandbox/d4/first", "/_design-sandbox/d4/review", "/_design-sandbox/d4/approve",
    };

    [Theory]
    [MemberData(nameof(Mockups))]
    public async Task Each_mockup_renders_in_development_and_labels_its_data_as_sample(string path)
    {
        var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Development")).CreateClient();

        var response = await client.GetAsync(path);

        response.EnsureSuccessStatusCode();
        var page = new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
        Assert.Contains("Sample data", page.Body!.TextContent);
    }

    [Theory]
    [InlineData("s3=kept&s1=use-a&s2=kept&s4=removed", "09:01.8", "Take 4 of a repeated take comes out", true)]
    [InlineData("s3=kept&s1=kept&s2=kept&s4=kept", "09:12.0", "No cuts.", true)]
    [InlineData("s3=kept&s1=removed&s2=kept&s4=kept", "09:12.0", "still has decisions to finish", false)]
    public async Task D4_approval_uses_the_selected_sample_plan(
        string query, string runtime, string evidence, bool canApprove)
    {
        var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Development")).CreateClient();
        var page = new HtmlParser().ParseDocument(
            await client.GetStringAsync($"/_design-sandbox/d4/approve?{query}"));

        Assert.Equal(runtime, page.QuerySelector(".runtime span:last-child")!.TextContent);
        Assert.Contains(evidence, page.QuerySelector(".approve-main")!.TextContent);
        Assert.Equal(canApprove, page.QuerySelector("[data-approve]") is not null);
    }

    [Theory]
    [InlineData("/_design-sandbox")]
    [InlineData("/_design-sandbox/d2/review")]
    public async Task Sandbox_is_not_served_outside_development(string path)
    {
        var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Production")).CreateClient();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
