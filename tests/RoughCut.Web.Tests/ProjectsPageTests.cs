using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

public sealed class ProjectsPageTests : IDisposable
{
    readonly TestApp factory = new();   // its own temporary storage, never App_Data

    public void Dispose() => factory.Dispose();

    const string ProjectsView = "~/Views/Projects/Index.cshtml";
    const string ProbePath = "/test/probe";
    static readonly DateTimeOffset Imported = new(2026, 11, 21, 14, 5, 0, TimeSpan.Zero);

    [Test]
    public async Task Projects_without_projects_leads_with_a_complete_import_form()
    {
        // Projects needs sign-in (FRD §5.3), so this uses the real app with a signed-in owner and no projects.
        using var app = new TestApp();
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        var page = await Load(await app.SignedInClientAsync("owner@example.com", "Correct-horse-9"), "/Projects");

        Assert.That(page.QuerySelector("#project-list"), Is.Null);
        var form = page.QuerySelector("form[method=post][enctype='multipart/form-data']");
        Assert.That(form, Is.Not.Null);
        Assert.That(form.QuerySelector("input[name=__RequestVerificationToken]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input[name=Title][required]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input[name=Consent][type=checkbox][required]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input[name=Recording][type=file][accept*='mp4'][required]"), Is.Not.Null);
    }

    [Test]
    public async Task Each_project_shows_its_source_state_and_rejected_projects_say_why()
    {
        var model = new ProjectsViewModel
        {
            Projects =
            [
                new("Lesson 4", SourceState.Ready, Imported, new MediaFacts(TimeSpan.FromSeconds(402), "H.264", "AAC", 30, 1920, 1080)),
                new("Intro retake", SourceState.Validating, Imported),
                new("Q&A batch", SourceState.Rejected, Imported, RejectionReason: "Variable frame rate detected."),
                new("Walkthrough", SourceState.Uploading, Imported),
            ],
        };

        var page = await Load(Probe(c => c.View(ProjectsView, model)), ProbePath);

        var rows = page.QuerySelectorAll("#project-list > li").Select(li => li.TextContent).ToArray();
        Assert.That(rows.Length, Is.EqualTo(4));
        Assert.That(rows[0], Does.Contain("Ready"));
        Assert.That(rows[0], Does.Contain("06:42"));
        Assert.That(rows[1], Does.Contain("Validating"));
        Assert.That(rows[2], Does.Contain("Rejected"));
        Assert.That(rows[2], Does.Contain("Variable frame rate detected."));
        Assert.That(rows[3], Does.Contain("Uploading"));
    }

    [Test]
    public async Task Refused_import_keeps_the_typed_title_and_marks_each_invalid_field()
    {
        var page = await Load(Probe(c =>
        {
            c.ModelState.AddModelError("Consent", "Confirm you have permission to process this recording.");
            c.ModelState.AddModelError("Recording", "This recording is outside the supported format.");
            c.ModelState.AddModelError("", "Storage is unavailable. Your original has not been replaced.");
            return c.View(ProjectsView, new ProjectsViewModel { Title = "Lesson draft" });
        }), ProbePath);

        var title = page.QuerySelector<IHtmlInputElement>("input[name=Title]")!;
        Assert.That(title.Value, Is.EqualTo("Lesson draft"));
        Assert.That(title.GetAttribute("aria-invalid"), Is.Null);
        Assert.That(page.QuerySelector("input[name=Consent][type=checkbox]")!.GetAttribute("aria-invalid"), Is.EqualTo("true"));
        Assert.That(page.QuerySelector("input[name=Recording]")!.GetAttribute("aria-invalid"), Is.EqualTo("true"));

        var text = page.Body!.TextContent;
        Assert.That(text, Does.Contain("Confirm you have permission to process this recording."));
        Assert.That(text, Does.Contain("This recording is outside the supported format."));
        Assert.That(text, Does.Contain("Storage is unavailable. Your original has not been replaced."));
    }

    [Test]
    public async Task Each_project_form_posts_to_its_own_route_with_one_antiforgery_token()
    {
        var ready = Guid.NewGuid();
        var preparing = Guid.NewGuid();
        var unfinished = Guid.NewGuid();
        var model = new ProjectsViewModel
        {
            Projects =
            [
                new("Lesson 4", SourceState.Ready, Imported, Id: ready),
                new("Intro retake", SourceState.Preparing, Imported, Id: preparing,
                    Preparing: new PreparingStatus(JobState.Failed, "Preparing", null, 6000, "Processing did not finish.", CanRetry: true)),
            ],
            UnfinishedDeletions = [new(unfinished, RoughCut.Web.Data.ProjectLifecycle.CleanupFailed, null)],
        };

        var page = await Load(Probe(c => c.View(ProjectsView, model)), ProbePath);

        var actions = page.QuerySelectorAll("main form").Select(f => f.GetAttribute("action")).ToArray();
        Assert.That(actions, Is.EquivalentTo(new[]
        {
            $"/Projects/{unfinished}/Delete",
            $"/Projects/{ready}/Edit",
            $"/Projects/{ready}/Duplicate",
            $"/Projects/{ready}/Delete",
            $"/Projects/{preparing}/RetryNormalize",
            $"/Projects/{preparing}/Edit",
            $"/Projects/{preparing}/Delete",
        }));   // the upload form has its own page, /Projects/New
        foreach (var form in page.QuerySelectorAll("main form"))
        {
            Assert.That(form.GetAttribute("method"), Is.EqualTo("post"));
            Assert.That(form.QuerySelectorAll("input[name=__RequestVerificationToken]"), Has.Length.EqualTo(1), form.GetAttribute("action"));
        }
    }

    [Test]
    public async Task Sample_preview_is_not_served_outside_development()
    {
        // Arrange
        using var app = new TestApp(environment: "Production");
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        var client = await app.SignedInClientAsync("owner@example.com", "Correct-horse-9");

        // Act
        var response = await client.GetAsync("/preview/projects");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Sample_preview_needs_sign_in_even_in_development()
    {
        // Arrange
        using var app = new TestApp(environment: "Development");
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        var response = await client.GetAsync("/preview/projects");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!;
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Does.StartWith("/Account/SignIn"));
    }

    HttpClient Probe(Func<Controller, IActionResult> render) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddSingleton(render);
            services.AddControllersWithViews().AddApplicationPart(typeof(ProbeController).Assembly);
        })).CreateClient();

    static async Task<IDocument> Load(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }
}

// Test harness: renders one view in isolation, so it stays reachable without a sign-in cookie.
[AllowAnonymous]
public sealed class ProbeController(Func<Controller, IActionResult> render) : Controller
{
    [HttpGet("/test/probe")]
    public IActionResult Get() => render(this);
}
