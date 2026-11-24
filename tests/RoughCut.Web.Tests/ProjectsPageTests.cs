using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

public sealed class ProjectsPageTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    const string ProjectsView = "~/Views/Projects/Index.cshtml";
    const string ProbePath = "/test/probe";
    static readonly DateTimeOffset Imported = new(2026, 11, 21, 14, 5, 0, TimeSpan.Zero);

    [Fact]
    public async Task Home_without_projects_leads_with_a_complete_import_form()
    {
        var page = await Load(factory.CreateClient(), "/");

        Assert.Null(page.QuerySelector("#project-list"));
        var form = page.QuerySelector("form[method=post][enctype='multipart/form-data']");
        Assert.NotNull(form);
        Assert.NotNull(form.QuerySelector("input[name=__RequestVerificationToken]"));
        Assert.NotNull(form.QuerySelector("input[name=Title][required]"));
        Assert.NotNull(form.QuerySelector("input[name=Consent][type=checkbox][required]"));
        Assert.NotNull(form.QuerySelector("input[name=Recording][type=file][accept*='mp4'][required]"));
    }

    [Fact]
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
        Assert.Equal(4, rows.Length);
        Assert.Contains("Ready", rows[0]);
        Assert.Contains("06:42", rows[0]);
        Assert.Contains("Validating", rows[1]);
        Assert.Contains("Rejected", rows[2]);
        Assert.Contains("Variable frame rate detected.", rows[2]);
        Assert.Contains("Uploading", rows[3]);
    }

    [Fact]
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
        Assert.Equal("Lesson draft", title.Value);
        Assert.Null(title.GetAttribute("aria-invalid"));
        Assert.Equal("true", page.QuerySelector("input[name=Consent][type=checkbox]")!.GetAttribute("aria-invalid"));
        Assert.Equal("true", page.QuerySelector("input[name=Recording]")!.GetAttribute("aria-invalid"));

        var text = page.Body!.TextContent;
        Assert.Contains("Confirm you have permission to process this recording.", text);
        Assert.Contains("This recording is outside the supported format.", text);
        Assert.Contains("Storage is unavailable. Your original has not been replaced.", text);
    }

    [Fact]
    public async Task On_small_screens_a_refused_import_opens_on_the_import_form()
    {
        var refused = await Load(Probe(c =>
        {
            c.ModelState.AddModelError("Recording", "This recording is outside the supported format.");
            return c.View(ProjectsView, new ProjectsViewModel());
        }), ProbePath);
        var fresh = await Load(factory.CreateClient(), "/");

        Assert.Equal("import", refused.QuerySelector("[data-start-pane]")?.GetAttribute("data-start-pane"));
        Assert.Equal("projects", fresh.QuerySelector("[data-start-pane]")?.GetAttribute("data-start-pane"));
    }

    [Fact]
    public async Task Small_screen_pane_bar_is_a_tab_list_with_one_tab_per_pane()
    {
        var page = await Load(factory.CreateClient(), "/");

        var tablist = page.QuerySelector("[data-start-pane] [role=tablist]");
        Assert.NotNull(tablist);
        Assert.False(string.IsNullOrWhiteSpace(tablist.GetAttribute("aria-label")));
        var tabs = tablist.QuerySelectorAll("button");
        Assert.Equal(2, tabs.Length);
        Assert.All(tabs, tab =>
        {
            Assert.Equal("tab", tab.GetAttribute("role"));
            Assert.NotNull(tab.GetAttribute("aria-selected"));
            Assert.NotNull(page.GetElementById(tab.GetAttribute("aria-controls") ?? ""));
        });
    }

    [Fact]
    public async Task Sample_preview_is_not_served_outside_development()
    {
        var client = factory.WithWebHostBuilder(b => b.UseEnvironment("Production")).CreateClient();

        var response = await client.GetAsync("/preview/projects");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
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

public sealed class ProbeController(Func<Controller, IActionResult> render) : Controller
{
    [HttpGet("/test/probe")]
    public IActionResult Get() => render(this);
}
