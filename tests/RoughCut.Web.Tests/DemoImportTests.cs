using System.Net;
using System.Net.Http.Headers;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

public sealed class DemoImportTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task A_consented_mp4_appears_on_projects_as_a_labelled_sample_row()
    {
        var client = Client("Development");

        var page = await Load(await Post(client, "Lesson 9", consent: true, "lesson.mp4", "video/mp4"));

        var row = Assert.Single(page.QuerySelectorAll("#project-list > li"));
        Assert.Contains("Lesson 9", row.TextContent);
        Assert.Contains("Ready", row.TextContent);
        Assert.NotNull(page.QuerySelector(".sample-note"));
    }

    [Fact]
    public async Task A_demo_import_can_be_opened_in_the_sample_review()
    {
        var client = Client("Development");

        var page = await Load(await Post(client, "Lesson 9", consent: true, "lesson.mp4", "video/mp4"));

        var open = page.QuerySelector("#project-list > li a[href^='/preview/source']");
        Assert.NotNull(open);
        Assert.Equal("Review sample", open.TextContent.Trim());
        Assert.Contains("Lesson 9", page.QuerySelector("main [role=status]")!.TextContent);
        var review = await client.GetStringAsync(open.GetAttribute("href"));
        Assert.Contains("sample", review, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_import_without_consent_is_refused_and_keeps_the_title()
    {
        var client = Client("Development");

        var page = await Load(await Post(client, "Lesson 9", consent: false, "lesson.mp4", "video/mp4"));

        Assert.Null(page.QuerySelector("#project-list"));
        Assert.Equal("Lesson 9", page.QuerySelector<IHtmlInputElement>("input[name=Title]")!.Value);
        Assert.Equal("true", page.QuerySelector("input[name=Consent][type=checkbox]")!.GetAttribute("aria-invalid"));
        Assert.Contains("Check the highlighted fields or time ranges.", page.Body!.TextContent);
        Assert.Contains("Confirm you have permission to process this recording.", page.Body.TextContent);
    }

    [Fact]
    public async Task A_file_that_is_not_an_mp4_is_refused_as_unsupported()
    {
        var client = Client("Development");

        var page = await Load(await Post(client, "Notes", consent: true, "notes.txt", "text/plain"));

        Assert.Null(page.QuerySelector("#project-list"));
        Assert.Equal("true", page.QuerySelector("input[name=Recording]")!.GetAttribute("aria-invalid"));
        Assert.Contains("This recording is outside the supported format.", page.Body!.TextContent);
    }

    [Fact]
    public async Task The_demo_import_is_not_served_outside_development()
    {
        var response = await Post(Client("Production"), "Lesson 9", consent: true, "lesson.mp4", "video/mp4");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    HttpClient Client(string environment) =>
        factory.WithWebHostBuilder(b => b.UseEnvironment(environment)).CreateClient();

    static async Task<HttpResponseMessage> Post(HttpClient client, string title, bool consent, string fileName, string type)
    {
        var home = new HtmlParser().ParseDocument(await client.GetStringAsync("/"));
        var token = home.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        var file = new ByteArrayContent([0, 0, 0, 24, 102, 116, 121, 112]);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        var form = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new StringContent(title), "Title" },
            { file, "Recording", fileName },
        };
        if (consent) form.Add(new StringContent("true"), "Consent");
        return await client.PostAsync("/Projects/Import", form);
    }

    static async Task<IDocument> Load(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }
}
