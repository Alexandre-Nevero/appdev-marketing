using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;

namespace RoughCut.Web.Tests;

// The whole app with its own temporary private storage and database, so tests never touch App_Data.
// Extra services (for example test job handlers) can be added through the constructor.
public sealed class TestApp(Action<IServiceCollection>? services = null, string environment = "Test")
    : WebApplicationFactory<Program>
{
    readonly string root = Directory.CreateTempSubdirectory("roughcut-app-").FullName;

    // The private storage folder, known before the app starts (tests can seed files there first).
    public string Root => root;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:Root"] = root,
                // Tests drive each job themselves; AutoPipelineTests call the pipeline directly.
                ["Jobs:AutoAnalyze"] = "false",
            }));
        // Tools come only from what a test configures: this computer's PATH must not change any outcome.
        builder.ConfigureServices(s => s.AddSingleton(RoughCut.Web.Media.ToolSearch.None));
        if (services is not null) builder.ConfigureServices(services);
    }

    public async Task CreateOwnerAsync(string userName, string password)
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.Migrate();
        var result = await scope.ServiceProvider.GetRequiredService<OwnerBootstrap>().CreateAsync(userName, password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors));
    }

    // A browser-like client that has signed in through the real sign-in form.
    public async Task<HttpClient> SignedInClientAsync(string userName, string password)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        var response = await client.PostAsync("/Account/SignIn", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = userName,
            ["Password"] = password,
            ["__RequestVerificationToken"] = token,
        }));
        if (response.StatusCode != System.Net.HttpStatusCode.Redirect)
            throw new InvalidOperationException($"Sign-in failed for {userName}.");
        return client;
    }

    // Runs code against the app's own database (for seeding test data).
    public void WithDb(Action<ApplicationDbContext> work)
    {
        using var scope = Services.CreateScope();
        work(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        TestDb.Drop(SqlServerStorage.ConnectionStringFor(root));   // this app's own SQL Server database
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }
}

// A started Development app with its single owner already signed in, shared by one fixture's tests. The design previews and the
// sandbox only exist there, and they are used to verify screen states.
public sealed class SignedInApp
{
    public const string Email = "owner@example.com";
    public const string Password = "Correct-horse-9";

    public TestApp App { get; } = new(environment: "Development");

    public HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await App.CreateOwnerAsync(Email, Password);
        Client = App.CreateClient();   // behaves like a browser: it follows the post-sign-in redirect
        var page = new HtmlParser().ParseDocument(await Client.GetStringAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        using var response = await Client.PostAsync("/Account/SignIn", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = Email,
            ["Password"] = Password,
            ["__RequestVerificationToken"] = token,
        }));
        response.EnsureSuccessStatusCode();
        // A refused sign-in re-renders the form with 200, so check that the redirect left the sign-in page.
        if (response.RequestMessage?.RequestUri?.AbsolutePath.StartsWith("/Account/SignIn", StringComparison.OrdinalIgnoreCase) != false)
            throw new InvalidOperationException($"Sign-in failed for {Email}.");
    }

    public Task DisposeAsync()
    {
        Client.Dispose();
        App.Dispose();
        return Task.CompletedTask;
    }
}
