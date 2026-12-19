using System.Net;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

// FRD §5.3: local cookie sign-in for the single owner, antiforgery on writes, no open registration.
public sealed class AccountTests
{
    const string OwnerName = "owner";
    const string Password = "Correct-horse-9";

    readonly TestApp app = new();

    [SetUp]
    public Task InitializeAsync() => app.CreateOwnerAsync(OwnerName, Password);

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    HttpClient Client() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static async Task<IHtmlDocument> Page(HttpResponseMessage response) =>
        new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

    // Loads the sign-in page (which also sets the antiforgery cookie) and posts the form like a browser would.
    static async Task<HttpResponseMessage> SignIn(HttpClient client, string userName, string password, string? returnUrl = null)
    {
        var page = await Page(await client.GetAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        var fields = new Dictionary<string, string>
        {
            ["UserName"] = userName,
            ["Password"] = password,
            ["__RequestVerificationToken"] = token,
        };
        if (returnUrl is not null) fields["ReturnUrl"] = returnUrl;
        return await client.PostAsync("/Account/SignIn", new FormUrlEncodedContent(fields));
    }

    static bool HasSignInCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
        && cookies.Any(c => c.StartsWith(".AspNetCore.Identity.Application=") && !c.Contains("expires=Thu, 01 Jan 1970"));

    [Test]
    public async Task The_sign_in_page_has_a_form_with_the_agreed_fields()
    {
        var page = await Page(await Client().GetAsync("/Account/SignIn"));

        var form = page.QuerySelector("form[method=post][action='/Account/SignIn']");
        Assert.That(form, Is.Not.Null);
        Assert.That(form.QuerySelector("input[name=UserName]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input[name=Password][type=password]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input[name=__RequestVerificationToken]"), Is.Not.Null);
    }

    [Test]
    public async Task The_sign_in_form_has_exactly_one_antiforgery_token_and_round_trips_ReturnUrl()
    {
        var page = await Page(await Client().GetAsync("/Account/SignIn?returnUrl=/Projects"));

        var form = page.QuerySelector("form[method=post][action='/Account/SignIn']");
        Assert.That(form, Is.Not.Null);
        Assert.That(form!.QuerySelectorAll("input[name=__RequestVerificationToken]").Length, Is.EqualTo(1));
        var returnUrl = form.QuerySelector("input[name=ReturnUrl][type=hidden]");
        Assert.That(returnUrl, Is.Not.Null);
        Assert.That(returnUrl!.GetAttribute("value"), Is.EqualTo("/Projects"));
    }

    [Test]
    public async Task The_right_password_signs_in_and_goes_to_projects()
    {
        // Arrange: owner created in SetUp
        // Act
        var response = await SignIn(Client(), OwnerName, Password);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/Projects"));
        Assert.That(HasSignInCookie(response), Is.True);
        var cookie = response.Headers.GetValues("Set-Cookie").First(c => c.StartsWith(".AspNetCore.Identity.Application="));
        Assert.That(cookie, Does.Contain("httponly").IgnoreCase);   // scripts cannot read it
        Assert.That(cookie, Does.Contain("samesite=strict").IgnoreCase);
    }

    [TestCase(OwnerName, "Wrong-horse-9")]
    [TestCase("nobody", Password)]
    public async Task A_wrong_username_or_password_gets_the_same_message_and_no_cookie(string userName, string password)
    {
        // Arrange: owner created in SetUp
        // Act
        var response = await SignIn(Client(), userName, password);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(HasSignInCookie(response), Is.False);
        Assert.That((await Page(response)).Body!.TextContent, Does.Contain("Username or password is incorrect."));
    }

    [TestCase("", Password)]
    [TestCase("   ", Password)]
    [TestCase(OwnerName, "")]
    [TestCase(OwnerName, "   ")]
    [TestCase("", "")]
    [TestCase(" ", " ")]
    public async Task Empty_or_whitespace_credentials_get_one_generic_error_and_no_cookie(string userName, string password)
    {
        var response = await SignIn(Client(), userName, password);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(HasSignInCookie(response), Is.False);
        var page = await Page(response);
        var summary = page.QuerySelector(".auth-error");
        Assert.That(summary, Is.Not.Null);
        Assert.That(summary!.TextContent.Trim(), Is.EqualTo("Username or password is incorrect."));
        Assert.That(page.QuerySelectorAll(".input-validation-error"), Is.Empty);
        Assert.That(page.QuerySelector("input[name=Password]")!.HasAttribute("value"), Is.False);
    }

    [Test]
    public async Task Five_wrong_passwords_lock_the_account_even_against_the_right_one()
    {
        var client = Client();
        for (var i = 0; i < 5; i++)
        {
            var wrong = await SignIn(client, OwnerName, "Wrong-horse-9");
            var text = (await Page(wrong)).Body!.TextContent;
            Assert.That(wrong.StatusCode == HttpStatusCode.OK && (text.Contains("incorrect") || text.Contains("Too many attempts")), Is.True, $"wrong attempt {i + 1} was not refused normally: {(int)wrong.StatusCode}");
        }

        var response = await SignIn(client, OwnerName, Password);

        Assert.That(HasSignInCookie(response), Is.False);
        Assert.That((await Page(response)).Body!.TextContent, Does.Contain("Too many attempts"));
    }

    [Test]
    public async Task A_post_without_the_antiforgery_token_is_refused()
    {
        var response = await Client().PostAsync("/Account/SignIn", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = OwnerName,
            ["Password"] = Password,
        }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(HasSignInCookie(response), Is.False);
    }

    [Test]
    public async Task Wake_without_an_antiforgery_token_is_refused()
    {
        var response = await Client().PostAsync("/Account/Wake", new StringContent(string.Empty));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Wake_with_the_antiforgery_header_token_succeeds()
    {
        var client = Client();
        var page = await Page(await client.GetAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        using var request = new HttpRequestMessage(HttpMethod.Post, "/Account/Wake")
        {
            Content = new StringContent(string.Empty),
        };
        request.Headers.Add("RequestVerificationToken", token);

        var response = await client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [TestCase("/Projects", "/Projects")]
    [TestCase("https://evil.example/steal", "/Projects")]   // never redirect to another site after sign-in
    [TestCase("//evil.example", "/Projects")]
    public async Task After_sign_in_only_local_return_addresses_are_followed(string returnUrl, string expected)
    {
        var response = await SignIn(Client(), OwnerName, Password, returnUrl);

        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo(expected));
    }

    [Test]
    public async Task Signing_out_clears_the_cookie()
    {
        var client = Client();
        await SignIn(client, OwnerName, Password);
        var page = await Page(await client.GetAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        var response = await client.PostAsync("/Account/SignOut",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var cleared = response.Headers.GetValues("Set-Cookie").First(c => c.StartsWith(".AspNetCore.Identity.Application="));
        Assert.That(cleared, Does.Contain("expires=Thu, 01 Jan 1970"));
    }

    [Test]
    public async Task There_is_no_registration_page()
    {
        var client = Client();
        await SignIn(client, OwnerName, Password);   // sign in first: the fallback policy sends everyone else to the form

        Assert.That((await client.GetAsync("/Account/Register")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
