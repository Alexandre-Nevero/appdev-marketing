using System.Net;
using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// The endpoints the redesigned editor and final-cut page call: undo/redo, Export (approve + render in one step),
// the export status poll, and the waveform peaks.
public sealed class EditorEndpointTests
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    const string Changed = "This project changed. Review the current version.";

    // No background worker: queued render jobs stay queued, so the status poll is deterministic.
    readonly TestApp app = new(services =>
        services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
    HttpClient client = null!;
    string owner = "";

    [SetUp]
    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync(Email, Password);
        app.WithDb(db => owner = db.Users.Single().Id);
        client = await app.SignedInClientAsync(Email, Password);
    }

    [TearDown]
    public Task DisposeAsync()
    {
        client.Dispose();
        app.Dispose();
        return Task.CompletedTask;
    }

    Guid SeedProject(string ownerId, int height = 1080)
    {
        var project = new Project { OwnerId = ownerId, Title = "Lesson", State = SourceState.Ready };
        app.WithDb(db =>
        {
            db.Projects.Add(project);
            db.Sources.Add(new Source
            {
                ProjectId = project.Id, DisplayName = "lesson.mp4", Sha256 = new string('a', 64), DurationMs = 6000, Bytes = 10,
                Width = height * 16 / 9, Height = height,
                StoredPath = Path.Combine(app.Root, "sources", project.Id.ToString("N"), "original.mp4"),
            });
            db.SaveChanges();
        });
        return project.Id;
    }

    async Task<T> Plans<T>(Func<PlanService, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<PlanService>());
    }

    async Task<IDocument> Page(string path) => new HtmlParser().ParseDocument(await client.GetStringAsync(path));

    async Task<string> Token() =>
        (await Page("/Projects")).QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

    async Task<HttpResponseMessage> Post(string path, Dictionary<string, string> form)
    {
        form["__RequestVerificationToken"] = await Token();
        return await client.PostAsync(path, new FormUrlEncodedContent(form));
    }

    static string Location(HttpResponseMessage response) =>
        response.Headers.Location!.IsAbsoluteUri ? response.Headers.Location.PathAndQuery : response.Headers.Location.OriginalString;

    async Task<JsonElement> Status(Guid project) =>
        JsonDocument.Parse(await client.GetStringAsync($"/Projects/{project}/Export/Status")).RootElement;

    // ---- undo / redo -------------------------------------------------------------------------------

    [Test]
    public async Task Undo_and_redo_posts_step_the_plan_and_return_to_the_editor()
    {
        var project = SeedProject(owner);
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));

        var undo = await Post($"/Projects/{project}/Plan/Undo", new() { ["expectedRevision"] = "1" });
        Assert.That(undo.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(Location(undo), Is.EqualTo($"/Projects/{project}/Review"));
        Assert.That((await Plans(p => p.CurrentAsync(owner, project)))!.Removed, Is.Empty);

        var editor = await Page($"/Projects/{project}/Review");
        Assert.That(editor.QuerySelector("[data-redo]")!.HasAttribute("disabled"), Is.False);
        Assert.That(editor.QuerySelector("[data-editor]")!.GetAttribute("data-revision"), Is.EqualTo("2"));

        var redo = await Post($"/Projects/{project}/Plan/Redo", new() { ["expectedRevision"] = "2" });
        Assert.That(redo.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Plans(p => p.CurrentAsync(owner, project)))!.Removed, Is.EqualTo([new PlanRange(1000, 2000)]));
    }

    [Test]
    public async Task Undo_from_a_stale_page_changes_nothing_and_says_why()
    {
        // Arrange
        var project = SeedProject(owner);
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));
        await Plans(p => p.RemoveAsync(owner, project, 1, 3000, 4000));

        // Act
        var undo = await Post($"/Projects/{project}/Plan/Undo", new() { ["expectedRevision"] = "1" });

        // Assert
        Assert.That(undo.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Plans(p => p.CurrentAsync(owner, project)))!.Revision, Is.EqualTo(2));
        Assert.That((await Page(Location(undo))).Body!.TextContent, Does.Contain(Changed));
    }

    [Test]
    public async Task Another_owners_plan_cannot_be_undone()
    {
        // Arrange
        app.WithDb(db =>
        {
            db.Users.Add(new Microsoft.AspNetCore.Identity.IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            db.SaveChanges();
        });
        var theirs = SeedProject("someone-else");

        // Act
        var undo = await Post($"/Projects/{theirs}/Plan/Undo", new() { ["expectedRevision"] = "0" });

        // Assert
        Assert.That(undo.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    // ---- Export: approve the exact cut, then render ------------------------------------------------

    [TestCase(null)]
    [TestCase(720)]
    public async Task Export_approves_the_shown_cut_and_queues_one_render_at_the_chosen_size(int? height)
    {
        var project = SeedProject(owner);
        var plan = (await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000))).Plan!;
        Assert.That((await Status(project)).GetProperty("state").GetString(), Is.EqualTo("none"));

        var form = new Dictionary<string, string> { ["expectedRevision"] = "1", ["digest"] = plan.Digest, ["height"] = height?.ToString() ?? "" };
        var start = await Post($"/Projects/{project}/Export/Start", form);

        Assert.That(start.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(Location(start), Is.EqualTo($"/Projects/{project}/Export"));
        app.WithDb(db =>
        {
            var approval = db.Approvals.Single(a => a.ProjectId == project);
            Assert.That(approval.PlanRevision, Is.EqualTo(1));
            var job = db.Jobs.Single(j => j.ProjectId == project && j.Type == JobType.Render);
            Assert.That(job.RequestKey, Is.EqualTo(ExportService.RequestKey(plan.Digest, height)));
            Assert.That(job.State, Is.EqualTo(JobState.Queued));
        });
        var status = await Status(project);
        Assert.That(status.GetProperty("state").GetString(), Is.EqualTo("queued"));
        Assert.That(status.GetProperty("done").GetBoolean(), Is.False);

        // Pressing Export again from the same page does not start a second render.
        await Post($"/Projects/{project}/Export/Start", form);
        app.WithDb(db => Assert.That(db.Jobs.Count(j => j.ProjectId == project && j.Type == JobType.Render), Is.EqualTo(1)));
    }

    [Test]
    public async Task Export_of_a_cut_that_changed_since_the_page_was_shown_approves_nothing()
    {
        // Arrange
        var project = SeedProject(owner);
        var shown = await Plans(p => p.CurrentAsync(owner, project));
        await Plans(p => p.RemoveAsync(owner, project, 0, 1000, 2000));

        // Act
        var start = await Post($"/Projects/{project}/Export/Start",
            new() { ["expectedRevision"] = "0", ["digest"] = shown!.Digest });

        // Assert
        Assert.That(start.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        app.WithDb(db =>
        {
            Assert.That(db.Approvals.Any(a => a.ProjectId == project), Is.False);
            Assert.That(db.Jobs.Any(j => j.ProjectId == project && j.Type == JobType.Render), Is.False);
        });
        Assert.That((await Page(Location(start))).Body!.TextContent, Does.Contain(Changed));
    }

    [Test]
    public async Task Export_refuses_a_size_larger_than_the_recording()
    {
        // Arrange
        var project = SeedProject(owner, height: 720);
        var plan = await Plans(p => p.CurrentAsync(owner, project));

        // Act
        await Post($"/Projects/{project}/Export/Start",
            new() { ["expectedRevision"] = "0", ["digest"] = plan!.Digest, ["height"] = "1080" });

        // Assert
        app.WithDb(db => Assert.That(db.Jobs.Any(j => j.ProjectId == project && j.Type == JobType.Render), Is.False));
    }

    [Test]
    public async Task The_final_cut_page_offers_only_sizes_the_recording_can_give()
    {
        var project = SeedProject(owner, height: 1080);

        var page = await Page($"/Projects/{project}/Export");
        var form = page.QuerySelector($"form[action='/Projects/{project}/Export/Start']")!;
        Assert.That(form.QuerySelectorAll("input[name=height]").Select(i => i.GetAttribute("value")), Is.EqualTo(["", "720"]));
        Assert.That(form.QuerySelector("input[name=expectedRevision]")!.GetAttribute("value"), Is.EqualTo("0"));
    }

    // ---- status and peaks belong to the owner ------------------------------------------------------

    [Test]
    public async Task Status_and_peaks_of_another_owners_project_are_not_found()
    {
        app.WithDb(db =>
        {
            db.Users.Add(new Microsoft.AspNetCore.Identity.IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            db.SaveChanges();
        });
        var theirs = SeedProject("someone-else");

        Assert.That((await client.GetAsync($"/Projects/{theirs}/Export/Status")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await client.GetAsync($"/Projects/{theirs}/peaks")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Peaks_of_a_missing_recording_are_not_found()
    {
        // Arrange
        var project = SeedProject(owner);   // the stored file was never written

        // Act and assert
        Assert.That((await client.GetAsync($"/Projects/{project}/peaks")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
