using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

public sealed class SandboxTests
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

    public static readonly string[] Mockups =
    [
        "/_design-sandbox",
        "/_design-sandbox/d1/first", "/_design-sandbox/d1/review", "/_design-sandbox/d1/approve",
        "/_design-sandbox/d2/first", "/_design-sandbox/d2/review", "/_design-sandbox/d2/approve",
        "/_design-sandbox/d3/first", "/_design-sandbox/d3/review", "/_design-sandbox/d3/approve",
        "/_design-sandbox/d4/first", "/_design-sandbox/d4/review", "/_design-sandbox/d4/approve",
    ];

    [TestCaseSource(nameof(Mockups))]
    public async Task Each_mockup_renders_in_development_and_labels_its_data_as_sample(string path)
    {
        var client = dev.Client;

        var response = await client.GetAsync(path);

        response.EnsureSuccessStatusCode();
        var page = new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
        Assert.That(page.Body!.TextContent, Does.Contain("Sample data"));
    }

    [TestCase("s3=kept&s1=use-a&s2=kept&s4=removed", "09:01.8", "Take 4 of a repeated take comes out", true)]
    [TestCase("s3=kept&s1=kept&s2=kept&s4=kept", "09:12.0", "No cuts.", true)]
    [TestCase("s3=kept&s1=removed&s2=kept&s4=kept", "09:12.0", "still has decisions to finish", false)]
    public async Task D4_approval_uses_the_selected_sample_plan(
        string query, string runtime, string evidence, bool canApprove)
    {
        var client = dev.Client;
        var page = new HtmlParser().ParseDocument(
            await client.GetStringAsync($"/_design-sandbox/d4/approve?{query}"));

        Assert.That(page.QuerySelector(".runtime span:last-child")!.TextContent, Is.EqualTo(runtime));
        Assert.That(page.QuerySelector(".approve-main")!.TextContent, Does.Contain(evidence));
        Assert.That(page.QuerySelector("[data-approve]") is not null, Is.EqualTo(canApprove));
    }

    [TestCase("/_design-sandbox")]
    [TestCase("/_design-sandbox/d2/review")]
    public async Task Sandbox_is_not_served_outside_development(string path)
    {
        // Arrange
        using var app = new TestApp(environment: "Production");
        await app.CreateOwnerAsync(SignedInApp.Email, SignedInApp.Password);
        var client = await app.SignedInClientAsync(SignedInApp.Email, SignedInApp.Password);

        // Act
        var response = await client.GetAsync(path);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
