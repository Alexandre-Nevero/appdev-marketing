using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// Behavioural tests for the shared-header sign-out control and POST /Account/SignOut round-trip.
public sealed class SignOutTests
{
    const string OwnerName = "owner";
    const string Password = "Correct-horse-9";
    const string SignOutAction = "/Account/SignOut";
    const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    static TestApp app = null!;
    static Guid projectId;

    [OneTimeSetUp]
    public static async Task StartAppAsync()
    {
        app = new TestApp(
            services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))),
            environment: "Development");
        await app.CreateOwnerAsync(OwnerName, Password);
        projectId = Guid.NewGuid();
        app.WithDb(db =>
        {
            var ownerId = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = projectId, OwnerId = ownerId, Title = "Demo clip", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = projectId, DisplayName = "demo.mp4", Sha256 = Sha, DurationMs = 12_000 });
            db.SaveChanges();
        });
    }

    [OneTimeTearDown]
    public static void StopApp() => app.Dispose();

    static HttpClient AnonymousClient() =>
        app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static Task<HttpClient> SignedInClientAsync() => app.SignedInClientAsync(OwnerName, Password);

    static async Task<IHtmlDocument> PageAsync(HttpResponseMessage response) =>
        new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

    static IElement SingleSignOutForm(IHtmlDocument page)
    {
        var form = Expect.Single(page.QuerySelectorAll($"form[action='{SignOutAction}']"));
        Assert.That(form.GetAttribute("method")?.ToLowerInvariant(), Is.EqualTo("post"));
        var token = Expect.Single(form.QuerySelectorAll("input[name='__RequestVerificationToken']"));
        Assert.That(token.GetAttribute("value"), Is.Not.Empty);
        var button = Expect.Single(form.QuerySelectorAll("button[type='submit']"));
        Assert.That(button.TextContent.Trim(), Is.EqualTo("Sign out"));
        return form;
    }

    [Test]
    public async Task Signed_in_projects_page_renders_one_sign_out_form_with_one_token()
    {
        using var client = await SignedInClientAsync();
        using var response = await client.GetAsync("/Projects");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await PageAsync(response);
        var form = SingleSignOutForm(page);
        Assert.That(form.Closest("header"), Is.Not.Null);
    }

    [Test]
    public async Task Posting_the_projects_sign_out_form_clears_the_cookie_and_locks_projects()
    {
        using var client = await SignedInClientAsync();
        var projects = await PageAsync(await client.GetAsync("/Projects"));
        var form = SingleSignOutForm(projects);
        var token = form.QuerySelector("input[name='__RequestVerificationToken']")!.GetAttribute("value")!;

        using var signOut = await client.PostAsync(form.GetAttribute("action"),
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
            }));

        Assert.That(signOut.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(signOut.Headers.Location?.OriginalString, Is.EqualTo("/Account/SignIn"));
        var cleared = Expect.Single(signOut.Headers.GetValues("Set-Cookie"),
            c => c.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
        Assert.That(cleared, Does.Contain("expires=Thu, 01 Jan 1970"));

        using var after = await client.GetAsync("/Projects");
        Assert.That(after.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = after.Headers.Location!;
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString,
            Does.StartWith("/Account/SignIn"));
    }

    [TestCase("/Projects")]
    [TestCase("/Projects/{0}/Review")]
    [TestCase("/Projects/{0}/Plan")]
    [TestCase("/Projects/{0}/Export")]
    [TestCase("/Setup")]
    [TestCase("/Home/Error")]
    [TestCase("/")]
    [TestCase("/demo")]
    [TestCase("/preview/projects")]
    [TestCase("/preview/source")]
    public async Task Every_signed_in_screen_except_sign_in_shows_one_sign_out_form(string pathTemplate)
    {
        using var client = await SignedInClientAsync();
        var path = string.Format(pathTemplate, projectId);
        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        var page = await PageAsync(response);
        var form = SingleSignOutForm(page);
        Assert.That(form.Closest("header"), Is.Not.Null, path);
    }

    [TestCase("/Account/SignIn")]
    [TestCase("/")]
    [TestCase("/demo")]
    [TestCase("/demo/source")]
    [TestCase("/demo/plan")]
    [TestCase("/demo/export")]
    public async Task Anonymous_pages_never_render_a_sign_out_form(string path)
    {
        using var client = AnonymousClient();
        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        var page = await PageAsync(response);
        Assert.That(page.QuerySelectorAll($"form[action='{SignOutAction}']"), Is.Empty, path);
        Assert.That(page.QuerySelector("header")?.TextContent, Does.Not.Contain("Sign out"), path);
    }

    [Test]
    public async Task The_sign_in_page_never_renders_a_sign_out_form_even_when_signed_in()
    {
        using var client = await SignedInClientAsync();
        using var response = await client.GetAsync("/Account/SignIn");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await PageAsync(response);
        Assert.That(page.QuerySelectorAll($"form[action='{SignOutAction}']"), Is.Empty);
        Assert.That(page.QuerySelector("header")?.TextContent, Does.Not.Contain("Sign out"));
    }

    [TestCase("/preview/projects")]
    [TestCase("/preview/source")]
    public async Task Anonymous_preview_requests_redirect_to_sign_in_without_rendering_sign_out(string path)
    {
        using var client = AnonymousClient();
        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), path);
        var location = response.Headers.Location!;
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString,
            Does.StartWith("/Account/SignIn"));
    }

    [Test]
    public async Task Posting_sign_out_without_an_antiforgery_token_is_refused_and_keeps_the_session()
    {
        using var client = await SignedInClientAsync();
        using var response = await client.PostAsync(SignOutAction, new FormUrlEncodedContent([]));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var stillSignedIn = await client.GetAsync("/Projects");
        Assert.That(stillSignedIn.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }
}
