using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Tests;

// F-001 rename (Update): the signed-in owner renames a project through the real form, Post, then Redirect, then Get.
// Projects are seeded directly: a ready 6-second source, like the FRD §6.1 fixture.
public sealed class ProjectEditTests
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    const string Stranger = "someone-else";
    const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    readonly TestApp app = new();
    HttpClient client = null!;
    string owner = "";
    Guid project;

    [SetUp]
    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync(Email, Password);
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            // This app has exactly one owner; a second account is inserted directly to prove isolation.
            db.Users.Add(new IdentityUser { Id = Stranger, UserName = "other", NormalizedUserName = "OTHER" });
            db.SaveChanges();
        });
        project = Seed(owner, "Lesson");
        client = await app.SignedInClientAsync(Email, Password);
    }

    [TearDown]
    public Task DisposeAsync()
    {
        client.Dispose();
        app.Dispose();
        return Task.CompletedTask;
    }

    Guid Seed(string ownerId, string title, ProjectLifecycle lifecycle = ProjectLifecycle.Active)
    {
        var id = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.Projects.Add(new Project { Id = id, OwnerId = ownerId, Title = title, State = SourceState.Ready, Lifecycle = lifecycle });
            db.Sources.Add(new Source { ProjectId = id, DisplayName = "lesson.mp4", Sha256 = Sha, DurationMs = 6000 });
            db.SaveChanges();
        });
        return id;
    }

    // Null once the project row is gone (a finished deletion removes it).
    string? SavedTitle(Guid id)
    {
        string? title = null;
        app.WithDb(db => title = db.Projects.AsNoTracking().Where(p => p.Id == id).Select(p => p.Title).SingleOrDefault());
        return title;
    }

    async Task<IDocument> PageAsync(string path)
    {
        var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }

    // A form post with a real antiforgery token, taken from the Projects page like a browser would.
    async Task<HttpResponseMessage> PostAsync(string path, params (string Name, string Value)[] fields)
    {
        var page = await PageAsync("/Projects");
        var token = page.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        return await client.PostAsync(path, new FormUrlEncodedContent(
            fields.Select(f => KeyValuePair.Create(f.Name, f.Value)).Append(KeyValuePair.Create("__RequestVerificationToken", token))));
    }

    async Task<T> Plans<T>(Func<PlanService, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<PlanService>());
    }

    [Test]
    public async Task Owner_renames_a_project_and_lands_on_the_list_with_the_new_title()
    {
        // Act
        var response = await PostAsync($"/Projects/{project}/Edit", ("Title", "  Lesson 5, second pass  "));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/Projects"));
        var list = await PageAsync("/Projects");
        Assert.That(list.QuerySelectorAll("#project-list h2").Select(h => h.TextContent), Is.EqualTo(new[] { "Lesson 5, second pass" }));
        Assert.That(SavedTitle(project), Is.EqualTo("Lesson 5, second pass"));
    }

    [Test]
    public async Task A_title_of_exactly_the_limit_is_saved()
    {
        // Arrange
        var title = new string('x', ImportService.TitleMaxLength);

        // Act
        var response = await PostAsync($"/Projects/{project}/Edit", ("Title", title));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(SavedTitle(project), Is.EqualTo(title));
    }

    [TestCase(0, ImportService.TitleRequired)]
    [TestCase(201, ImportService.TitleTooLong)]
    public async Task A_blank_or_too_long_title_comes_back_with_one_error_and_saves_nothing(int length, string message)
    {
        // Arrange
        var typed = new string('x', length);

        // Act
        var response = await PostAsync($"/Projects/{project}/Edit", ("Title", typed));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
        var errors = page.QuerySelectorAll("main .field-validation-error, main .validation-summary-errors li")
            .Select(e => e.TextContent.Trim()).ToArray();
        Assert.That(errors, Is.EqualTo(new[] { message }));
        var input = page.QuerySelector<IHtmlInputElement>("main form input[name=Title]")!;
        Assert.That(input.Value, Is.EqualTo(typed));
        Assert.That(input.GetAttribute("aria-invalid"), Is.EqualTo("true"));
        Assert.That(page.QuerySelector("#current-title")?.TextContent, Is.EqualTo("Lesson"));
        Assert.That(SavedTitle(project), Is.EqualTo("Lesson"));
    }

    [TestCase(Stranger, ProjectLifecycle.Active)]
    [TestCase("", ProjectLifecycle.Deleting)]
    [TestCase("", ProjectLifecycle.CleanupFailed)]
    [TestCase("", ProjectLifecycle.Deleted)]
    public async Task A_project_that_is_not_the_owners_active_project_is_not_found(string ownerId, ProjectLifecycle lifecycle)
    {
        // Arrange
        var other = Seed(ownerId == "" ? owner : ownerId, "Not yours to rename", lifecycle);

        // Act and assert
        Assert.That((await client.GetAsync($"/Projects/{other}/Edit")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await PostAsync($"/Projects/{other}/Edit", ("Title", "Taken over"))).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await PostAsync($"/Projects/{other}/Edit", ("Title", ""))).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        // The worker may finish an unfinished deletion meanwhile (StartupCleanup) and remove the row.
        var unfinished = lifecycle is ProjectLifecycle.Deleting or ProjectLifecycle.CleanupFailed;
        Assert.That(SavedTitle(other), unfinished
            ? Is.EqualTo("Not yours to rename").Or.Null
            : Is.EqualTo("Not yours to rename"));
    }

    [Test]
    public async Task A_posted_id_field_cannot_redirect_the_rename_to_another_project()
    {
        // Arrange: a second project of the same owner, named only by a form field
        var second = Seed(owner, "Second lesson");

        // Act
        var response = await PostAsync($"/Projects/{project}/Edit", ("id", second.ToString()), ("Title", "Renamed"));

        // Assert: the route's project is renamed, the field's is untouched
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(SavedTitle(project), Is.EqualTo("Renamed"));
        Assert.That(SavedTitle(second), Is.EqualTo("Second lesson"));
    }

    [Test]
    public async Task Renaming_an_approved_project_keeps_its_approval()
    {
        var plan = (await Plans(p => p.CurrentAsync(owner, project)))!;
        var approval = await Plans(p => p.ApproveAsync(owner, project, plan.Revision, plan.Digest, reviewed: true));
        Assert.That(approval.Error, Is.Null);

        var response = await PostAsync($"/Projects/{project}/Edit", ("Title", "Renamed after approval"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var after = (await Plans(p => p.CurrentAsync(owner, project)))!;
        Assert.That(after.Approval, Is.EqualTo(ApprovalState.Approved));
        Assert.That(after.ApprovalId, Is.EqualTo(approval.ApprovalId));
        Assert.That(after.Digest, Is.EqualTo(plan.Digest));
        Assert.That((await Plans(p => p.ApprovedSnapshotAsync(project)))?.Id, Is.EqualTo(approval.ApprovalId));
        app.WithDb(db => Assert.That(db.Approvals.Single(a => a.ProjectId == project).RevokedAtUtc, Is.Null));
    }

    [Test]
    public async Task The_rename_form_posts_to_its_project_with_one_antiforgery_token()
    {
        var page = await PageAsync($"/Projects/{project}/Edit");

        var form = Expect.Single(page.QuerySelectorAll("main form"));
        Assert.That(form.GetAttribute("action"), Is.EqualTo($"/Projects/{project}/Edit"));
        Assert.That(form.GetAttribute("method"), Is.EqualTo("post"));
        Assert.That(form.QuerySelectorAll("input[name=__RequestVerificationToken]"), Has.Length.EqualTo(1));
        var title = (IHtmlInputElement)form.QuerySelector("input[name=Title][required]")!;
        Assert.That(title.Value, Is.EqualTo("Lesson"));
        Assert.That(form.QuerySelector($"label[for={title.Id}]")?.TextContent, Is.EqualTo("Video title"));

        // The project card's menu renames in place, through the same action and field.
        var list = await PageAsync("/Projects");
        var inline = Expect.Single(list.QuerySelectorAll($"#project-list form[action='/Projects/{project}/Edit']"));
        Assert.That(inline.GetAttribute("method"), Is.EqualTo("post"));
        Assert.That(inline.QuerySelectorAll("input[name=__RequestVerificationToken]"), Has.Length.EqualTo(1));
        Assert.That(((IHtmlInputElement)inline.QuerySelector("input[name=Title][required]")!).Value, Is.EqualTo("Lesson"));
    }

    [Test]
    public async Task A_rename_without_the_antiforgery_token_is_refused()
    {
        // Act
        var response = await client.PostAsync($"/Projects/{project}/Edit",
            new FormUrlEncodedContent([KeyValuePair.Create("Title", "No token")]));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(SavedTitle(project), Is.EqualTo("Lesson"));
    }

    // Every post redirects to the address it used before the controllers named actions instead of paths.
    // {0} is the project, {1} an ID that matches nothing.
    [TestCase("/Projects/{0}/Delete", "confirm=true", "/Projects")]
    [TestCase("/Projects/{0}/Source/Transcript/Correct", "", "/Projects/{0}/Review")]
    [TestCase("/Projects/{0}/Plan/Decide", "choice=maybe", "/Projects/{0}/Review")]
    [TestCase("/Projects/{0}/Plan/Decide", "expectedRevision=0|candidateId={1}|choice=Keep|returnUrl=/Projects/{0}/Plan?from=review",
        "/Projects/{0}/Plan?from=review")]
    [TestCase("/Projects/{0}/Plan/Decide", "expectedRevision=0|candidateId={1}|choice=Keep|returnUrl=https://elsewhere.example/",
        "/Projects/{0}/Review")]
    // The cut plan is checked on the final-cut page, so a manual cut with no return address lands there.
    [TestCase("/Projects/{0}/Plan/Remove", "expectedRevision=0|startMs=1000|endMs=2000", "/Projects/{0}/Export")]
    [TestCase("/Projects/{0}/Plan/Remove", "", "/Projects/{0}/Export")]
    [TestCase("/Projects/{0}/Plan/Remove", "expectedRevision=0|startMs=1000|endMs=2000|returnUrl=/Projects/{0}/Review", "/Projects/{0}/Review")]
    [TestCase("/Projects/{0}/Export/Render", "approvalId={1}", "/Projects/{0}/Export")]
    public async Task Each_post_redirects_to_the_same_address_as_before(string path, string fields, string expected)
    {
        // Arrange
        var nothing = Guid.NewGuid();
        string Fill(string text) => string.Format(text, project, nothing);

        // Act
        var response = await PostAsync(Fill(path), [.. fields.Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Select(Fill).Select(f => f.Split('=', 2)).Select(f => (f[0], f[1]))]);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo(Fill(expected)));
    }
}
