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
[Category("RealMedia")]
public sealed class ProjectsImportTests
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    readonly TestApp app = new(services =>
        services.Configure<LocalToolsOptions>(tools => tools.FfprobePath = TestTools.Ffprobe()));

    [SetUp]
    public Task InitializeAsync() => app.CreateOwnerAsync(Email, Password);

    [TearDown]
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

    [Test]
    public async Task Projects_needs_sign_in()
    {
        // Arrange
        var anonymous = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        var response = await anonymous.GetAsync("/Projects");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!;
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Does.StartWith("/Account/SignIn"));
    }

    [Test]
    public async Task A_supported_recording_becomes_a_ready_row_with_its_media_facts()
    {
        // Arrange
        var client = await app.SignedInClientAsync(Email, Password);

        // Act
        var response = await Import(client, "valid.mp4", title: "Lesson 4 - Recursion");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Does.Match("^/Projects/[0-9a-f-]{36}$"));   // the new project's processing page
        var row = Expect.Single(Rows(await Page(await client.GetAsync("/Projects"))));
        Assert.That(row, Does.Contain("Lesson 4 - Recursion"));
        Assert.That(row, Does.Contain("Ready"));
        Assert.That(row, Does.Contain("00:02"));   // 2 s from ffprobe, shown like Bennett's design
    }

    [Test]
    public async Task An_unsupported_recording_becomes_a_rejected_row_that_says_why()
    {
        var client = await app.SignedInClientAsync(Email, Password);

        await Import(client, "hdr-hlg.mp4", title: "Q&A batch 2");

        var row = Expect.Single(Rows(await Page(await client.GetAsync("/Projects"))));
        Assert.That(row, Does.Contain("Rejected"));
        Assert.That(row, Does.Contain("Turn off HDR video"));
    }

    [Test]
    public async Task Missing_consent_is_refused_on_the_page_and_the_title_is_kept()
    {
        // Arrange
        var client = await app.SignedInClientAsync(Email, Password);

        // Act
        var response = await Import(client, "valid.mp4", title: "Lesson draft", consent: false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("input[name=Title]")!.GetAttribute("value"), Is.EqualTo("Lesson draft"));
        Assert.That(page.QuerySelector("input[name=Consent][type=checkbox]")!.GetAttribute("aria-invalid"), Is.EqualTo("true"));
        Assert.That(page.Body!.TextContent, Does.Contain("Confirm you have permission to process this recording."));
        Assert.That(page.Body.TextContent, Does.Contain("Check the highlighted fields or time ranges."));   // ERR-001
        Assert.That(Rows(page), Is.Empty);
    }

    [Test]
    public async Task Missing_file_is_refused_on_the_recording_field()
    {
        // Arrange
        var client = await app.SignedInClientAsync(Email, Password);

        // Act
        var page = await Page(await Import(client, fixture: null));

        // Assert
        Assert.That(page.QuerySelector("input[name=Recording]")!.GetAttribute("aria-invalid"), Is.EqualTo("true"));
        Assert.That(page.Body!.TextContent, Does.Contain("Choose an MP4 recording."));
    }

    [Test]
    public async Task An_import_without_the_antiforgery_token_is_refused()
    {
        // Arrange
        var client = await app.SignedInClientAsync(Email, Password);
        var form = new MultipartFormDataContent { { new StringContent("Lesson"), "Title" }, { new StringContent("true"), "Consent" } };

        // Act
        var response = await client.PostAsync("/Projects/Import", form);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Without_ffprobe_the_page_says_a_local_dependency_is_unavailable()
    {
        // Arrange
        using var noTools = new TestApp();
        await noTools.CreateOwnerAsync(Email, Password);
        var client = await noTools.SignedInClientAsync(Email, Password);

        // Act
        var page = await Page(await Import(client, "valid.mp4"));

        // Assert
        Assert.That(page.Body!.TextContent, Does.Contain("A local processing dependency is unavailable. Check setup."));   // ERR-006
        Assert.That(Rows(page), Is.Empty);
    }

    [Test]
    public async Task Only_the_signed_in_owners_projects_are_listed()
    {
        // Arrange
        app.WithDb(db =>
        {
            db.Users.Add(new IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            var project = new Project { OwnerId = "someone-else", Title = "Not yours", State = SourceState.Ready };
            db.Projects.Add(project);
            db.Sources.Add(new Source { ProjectId = project.Id, DisplayName = "x.mp4", Sha256 = "x" });
            db.SaveChanges();
        });
        var client = await app.SignedInClientAsync(Email, Password);

        // Act
        var page = await Page(await client.GetAsync("/Projects"));

        // Assert
        Assert.That(page.Body!.TextContent, Does.Not.Contain("Not yours"));
    }

    [Test]
    public void The_demo_import_is_gone()
    {
        // Act
        var web = typeof(Program).Assembly;

        // Assert
        Assert.That(web.GetType("RoughCut.Web.Controllers.DemoImportController"), Is.Null);
        Assert.That(web.GetType("RoughCut.Web.Controllers.DemoImports"), Is.Null);
    }
}
