using System.Net;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

// FRD §5.3: local cookie sign-in for the single owner, antiforgery on writes, no open registration.
public sealed class AccountTests : IAsyncLifetime
{
    const string OwnerName = "owner";
    const string Password = "Correct-horse-9";

    readonly TestApp app = new();

    public Task InitializeAsync() => app.CreateOwnerAsync(OwnerName, Password);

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

    [Fact]
    public async Task The_sign_in_page_has_a_form_with_the_agreed_fields()
    {
        var page = await Page(await Client().GetAsync("/Account/SignIn"));

        var form = page.QuerySelector("form[method=post][action='/Account/SignIn']");
        Assert.NotNull(form);
        Assert.NotNull(form.QuerySelector("input[name=UserName]"));
        Assert.NotNull(form.QuerySelector("input[name=Password][type=password]"));
        Assert.NotNull(form.QuerySelector("input[name=__RequestVerificationToken]"));
    }

    [Fact]
    public async Task The_right_password_signs_in_and_goes_to_projects()
    {
        var response = await SignIn(Client(), OwnerName, Password);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Projects", response.Headers.Location?.OriginalString);
        Assert.True(HasSignInCookie(response));
        var cookie = response.Headers.GetValues("Set-Cookie").First(c => c.StartsWith(".AspNetCore.Identity.Application="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);   // scripts cannot read it
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(OwnerName, "Wrong-horse-9")]
    [InlineData("nobody", Password)]
    public async Task A_wrong_username_or_password_gets_the_same_message_and_no_cookie(string userName, string password)
    {
        var response = await SignIn(Client(), userName, password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(HasSignInCookie(response));
        Assert.Contains("Username or password is incorrect.", (await Page(response)).Body!.TextContent);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_against_the_right_one()
    {
        var client = Client();
        for (var i = 0; i < 5; i++)
        {
            var wrong = await SignIn(client, OwnerName, "Wrong-horse-9");
            var text = (await Page(wrong)).Body!.TextContent;
            Assert.True(wrong.StatusCode == HttpStatusCode.OK && (text.Contains("incorrect") || text.Contains("Too many attempts")),
                $"wrong attempt {i + 1} was not refused normally: {(int)wrong.StatusCode}");
        }

        var response = await SignIn(client, OwnerName, Password);

        Assert.False(HasSignInCookie(response));
        Assert.Contains("Too many attempts", (await Page(response)).Body!.TextContent);
    }

    [Fact]
    public async Task A_post_without_the_antiforgery_token_is_refused()
    {
        var response = await Client().PostAsync("/Account/SignIn", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = OwnerName,
            ["Password"] = Password,
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(HasSignInCookie(response));
    }

    [Theory]
    [InlineData("/Projects", "/Projects")]
    [InlineData("https://evil.example/steal", "/Projects")]   // never redirect to another site after sign-in
    [InlineData("//evil.example", "/Projects")]
    public async Task After_sign_in_only_local_return_addresses_are_followed(string returnUrl, string expected)
    {
        var response = await SignIn(Client(), OwnerName, Password, returnUrl);

        Assert.Equal(expected, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Signing_out_clears_the_cookie()
    {
        var client = Client();
        await SignIn(client, OwnerName, Password);
        var page = await Page(await client.GetAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        var response = await client.PostAsync("/Account/SignOut",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var cleared = response.Headers.GetValues("Set-Cookie").First(c => c.StartsWith(".AspNetCore.Identity.Application="));
        Assert.Contains("expires=Thu, 01 Jan 1970", cleared);
    }

    [Fact]
    public async Task There_is_no_registration_page()
    {
        var client = Client();
        await SignIn(client, OwnerName, Password);   // sign in first: the fallback policy sends everyone else to the form

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Account/Register")).StatusCode);
    }
}
