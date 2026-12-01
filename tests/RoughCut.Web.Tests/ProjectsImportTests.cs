using System.Net;
using System.Net.Http.Headers;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// The real Projects page and import (F-001, US-001, TC-001) through the real form, replacing the demo import.
[Trait("Category", "RealMedia")]
public sealed class ProjectsImportTests : IAsyncLifetime
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    readonly TestApp app = new(services =>
        services.Configure<LocalToolsOptions>(tools => tools.FfprobePath = TestTools.Ffprobe()));

    public Task InitializeAsync() => app.CreateOwnerAsync(Email, Password);

    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    static async Task<IDocument> Page(HttpResponseMessage response) =>
        new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

    // Posts the Projects page form like a browser: antiforgery token from the page, then the fields.
    static async Task<HttpResponseMessage> Import(HttpClient client, string? fixture, string title = "Lesson 1", bool consent = true)
    {
        var page = await Page(await client.GetAsync("/Projects"));
        var token = page.QuerySelector("form.import-form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        var form = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new StringContent(title), "Title" },
        };
        if (consent) form.Add(new StringContent("true"), "Consent");
        if (fixture is not null)
        {
            var file = new ByteArrayContent(File.ReadAllBytes(Path.Combine(Fixtures, fixture)));
            file.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
            form.Add(file, "Recording", fixture);
        }
        return await client.PostAsync("/Projects/Import", form);
    }

    static string[] Rows(IDocument page) => [.. page.QuerySelectorAll("#project-list > li").Select(li => li.TextContent)];

    [Fact]
    public async Task Projects_needs_sign_in()
    {
        var anonymous = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await anonymous.GetAsync("/Projects");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.StartsWith("/Account/SignIn", location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString);
    }

    [Fact]
    public async Task A_supported_recording_becomes_a_ready_row_with_its_media_facts()
    {
        var client = await app.SignedInClientAsync(Email, Password);

        var response = await Import(client, "valid.mp4", title: "Lesson 4 - Recursion");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Projects", response.Headers.Location?.OriginalString);
        var row = Assert.Single(Rows(await Page(await client.GetAsync("/Projects"))));
        Assert.Contains("Lesson 4 - Recursion", row);
        Assert.Contains("Ready", row);
        Assert.Contains("00:02", row);   // 2 s from ffprobe, shown like Bennett's design
    }

    [Fact]
    public async Task An_unsupported_recording_becomes_a_rejected_row_that_says_why()
    {
        var client = await app.SignedInClientAsync(Email, Password);

        await Import(client, "vfr.mp4", title: "Q&A batch 2");

        var row = Assert.Single(Rows(await Page(await client.GetAsync("/Projects"))));
        Assert.Contains("Rejected", row);
        Assert.Contains("Variable frame rate detected.", row);
    }

    [Fact]
    public async Task Missing_consent_is_refused_on_the_page_and_the_title_is_kept()
    {
        var client = await app.SignedInClientAsync(Email, Password);

        var response = await Import(client, "valid.mp4", title: "Lesson draft", consent: false);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await Page(response);
        Assert.Equal("Lesson draft", page.QuerySelector("input[name=Title]")!.GetAttribute("value"));
        Assert.Equal("true", page.QuerySelector("input[name=Consent][type=checkbox]")!.GetAttribute("aria-invalid"));
        Assert.Contains("Confirm you have permission to process this recording.", page.Body!.TextContent);
        Assert.Contains("Check the highlighted fields or time ranges.", page.Body.TextContent);   // ERR-001
        Assert.Empty(Rows(page));
    }

    [Fact]
    public async Task Missing_file_is_refused_on_the_recording_field()
    {
        var client = await app.SignedInClientAsync(Email, Password);

        var page = await Page(await Import(client, fixture: null));

        Assert.Equal("true", page.QuerySelector("input[name=Recording]")!.GetAttribute("aria-invalid"));
        Assert.Contains("Choose an MP4 recording.", page.Body!.TextContent);
    }

    [Fact]
    public async Task An_import_without_the_antiforgery_token_is_refused()
    {
        var client = await app.SignedInClientAsync(Email, Password);
        var form = new MultipartFormDataContent { { new StringContent("Lesson"), "Title" }, { new StringContent("true"), "Consent" } };

        var response = await client.PostAsync("/Projects/Import", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Without_ffprobe_the_page_says_a_local_dependency_is_unavailable()
    {
        using var noTools = new TestApp();
        await noTools.CreateOwnerAsync(Email, Password);
        var client = await noTools.SignedInClientAsync(Email, Password);

        var page = await Page(await Import(client, "valid.mp4"));

        Assert.Contains("A local processing dependency is unavailable. Check setup.", page.Body!.TextContent);   // ERR-006
        Assert.Empty(Rows(page));
    }

    [Fact]
    public async Task Only_the_signed_in_owners_projects_are_listed()
    {
        app.WithDb(db =>
        {
            db.Users.Add(new IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            var project = new Project { OwnerId = "someone-else", Title = "Not yours", State = SourceState.Ready };
            db.Projects.Add(project);
            db.Sources.Add(new Source { ProjectId = project.Id, DisplayName = "x.mp4", Sha256 = "x" });
            db.SaveChanges();
        });
        var client = await app.SignedInClientAsync(Email, Password);

        var page = await Page(await client.GetAsync("/Projects"));

        Assert.DoesNotContain("Not yours", page.Body!.TextContent);
    }

    [Fact]
    public void The_demo_import_is_gone()
    {
        var web = typeof(Program).Assembly;

        Assert.Null(web.GetType("RoughCut.Web.Controllers.DemoImportController"));
        Assert.Null(web.GetType("RoughCut.Web.Controllers.DemoImports"));
    }
}
