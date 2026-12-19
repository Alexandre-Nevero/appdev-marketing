using System.Net;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Hosting;

namespace RoughCut.Web.Tests;

// FRD §5.3: cookie sign-in, sign-out and account creation, antiforgery on every write.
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
        // Act
        var response = await SignIn(Client(), userName, password);

        // Assert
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
        // Act
        var response = await Client().PostAsync("/Account/Wake", new StringContent(string.Empty));

        // Assert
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
        // Act
        var response = await SignIn(Client(), OwnerName, Password, returnUrl);

        // Assert
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo(expected));
    }

    [Test]
    public async Task Signing_out_clears_the_cookie()
    {
        // Arrange
        var client = Client();
        await SignIn(client, OwnerName, Password);
        var page = await Page(await client.GetAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        // Act
        var response = await client.PostAsync("/Account/SignOut",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var cleared = response.Headers.GetValues("Set-Cookie").First(c => c.StartsWith(".AspNetCore.Identity.Application="));
        Assert.That(cleared, Does.Contain("expires=Thu, 01 Jan 1970"));
    }

    // ---- creating an account ---------------------------------------------------------------------

    const string NewName = "newcomer";
    const string NewPassword = "Fresh-start-42";

    // Loads the register page (which sets the antiforgery cookie) and posts the form like a browser would.
    static async Task<HttpResponseMessage> Register(HttpClient client, string userName, string password, string confirm)
    {
        var page = await Page(await client.GetAsync("/Account/Register"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        return await client.PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = userName,
            ["Password"] = password,
            ["ConfirmPassword"] = confirm,
            ["__RequestVerificationToken"] = token,
        }));
    }

    async Task<bool> UserExists(string userName)
    {
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>().FindByNameAsync(userName) is not null;
    }

    [Test]
    public async Task The_register_page_has_a_form_with_the_agreed_fields_and_links_back_to_sign_in()
    {
        // Act
        var page = await Page(await Client().GetAsync("/Account/Register"));

        // Assert
        var form = page.QuerySelector("form[method=post][action='/Account/Register']");
        Assert.That(form, Is.Not.Null);
        Assert.That(form!.QuerySelector("input[name=UserName]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input[name=Password][type=password]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input[name=ConfirmPassword][type=password]"), Is.Not.Null);
        Assert.That(form.QuerySelectorAll("input[name=__RequestVerificationToken]").Length, Is.EqualTo(1));
        Assert.That(page.QuerySelector("a[href='/Account/SignIn']"), Is.Not.Null);
    }

    [Test]
    public async Task The_sign_in_page_links_to_register()
    {
        // Act
        var page = await Page(await Client().GetAsync("/Account/SignIn"));

        // Assert
        Assert.That(page.QuerySelector("a[href='/Account/Register']"), Is.Not.Null);
    }

    [Test]
    public async Task A_new_account_is_created_signed_in_and_sent_to_its_projects()
    {
        // Arrange
        var client = Client();

        // Act
        var response = await Register(client, NewName, NewPassword, NewPassword);

        // Assert: Post/Redirect/Get to the project list, with the sign-in cookie set
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/Projects"));
        Assert.That(HasSignInCookie(response), Is.True);
        Assert.That(await UserExists(NewName), Is.True);
        Assert.That((await client.GetAsync("/Projects")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_new_account_can_sign_out_and_sign_in_again()
    {
        // Arrange
        await Register(Client(), NewName, NewPassword, NewPassword);

        // Act
        var response = await SignIn(Client(), NewName, NewPassword);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(HasSignInCookie(response), Is.True);
    }

    [TestCase("", NewPassword, NewPassword, "UserName", "Enter a username.")]
    [TestCase("ab", NewPassword, NewPassword, "UserName", "Use 3 to 64 characters for the username.")]
    [TestCase("has space", NewPassword, NewPassword, "UserName", "Use only letters, digits and . _ @ + - in the username.")]
    [TestCase(NewName, "", "", "Password", "Enter a password.")]
    [TestCase(NewName, "Sh0rt!", "Sh0rt!", "Password", "Use at least 8 characters for the password.")]
    [TestCase(NewName, NewPassword, "Different-42", "ConfirmPassword", "The two passwords do not match.")]
    public async Task An_invalid_form_is_shown_again_with_the_message_next_to_the_field_and_no_account_is_made(
        string userName, string password, string confirm, string field, string message)
    {
        // Arrange
        var client = Client();

        // Act
        var response = await Register(client, userName, password, confirm);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector($"span[data-valmsg-for={field}]")?.TextContent, Is.EqualTo(message));
        Assert.That(page.QuerySelector("input[name=Password]")?.GetAttribute("value"), Is.Null.Or.Empty);   // never echoed
        Assert.That(HasSignInCookie(response), Is.False);
        if (userName.Length > 0) Assert.That(await UserExists(userName), Is.False);
    }

    [Test]
    public async Task A_password_without_a_symbol_is_refused_by_the_identity_rules()
    {
        // Act
        var response = await Register(Client(), NewName, "NoSymbols123", "NoSymbols123");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("span[data-valmsg-for=Password]")?.TextContent, Does.Contain("non alphanumeric"));
        Assert.That(await UserExists(NewName), Is.False);
    }

    [Test]
    public async Task A_username_that_is_taken_is_refused()
    {
        // Act: the owner made in SetUp already has this name
        var response = await Register(Client(), OwnerName, NewPassword, NewPassword);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("span[data-valmsg-for=UserName]")?.TextContent, Does.Contain("already taken"));
        Assert.That(HasSignInCookie(response), Is.False);
    }

    [Test]
    public async Task A_register_post_without_the_antiforgery_token_is_refused()
    {
        // Act
        var response = await Client().PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = NewName,
            ["Password"] = NewPassword,
            ["ConfirmPassword"] = NewPassword,
        }));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await UserExists(NewName), Is.False);
    }

    [Test]
    public async Task A_hosted_copy_keeps_registration_closed_unless_it_is_allowed()
    {
        // Arrange: Cutlist reachable from other computers (Network:LoopbackOnly = false)
        using var hosted = app.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.PostConfigure<NetworkOptions>(o => o.LoopbackOnly = false)));
        using var allowed = app.WithWebHostBuilder(b =>
        {
            b.UseSetting("Account:AllowRegistration", "true");
            b.ConfigureServices(s => s.PostConfigure<NetworkOptions>(o => o.LoopbackOnly = false));
        });

        // Act
        var closed = await hosted.CreateClient().GetAsync("/Account/Register");
        var open = await allowed.CreateClient().GetAsync("/Account/Register");
        var signIn = await Page(await hosted.CreateClient().GetAsync("/Account/SignIn"));

        // Assert
        Assert.That(closed.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(open.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(signIn.QuerySelector("a[href='/Account/Register']"), Is.Null);
    }
}
