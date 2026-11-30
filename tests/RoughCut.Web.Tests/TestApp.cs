using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;

namespace RoughCut.Web.Tests;

// The whole app with its own temporary private storage and database, so tests never touch App_Data.
// Extra services (for example test job handlers) can be added through the constructor.
public sealed class TestApp(Action<IServiceCollection>? services = null) : WebApplicationFactory<Program>
{
    readonly string root = Directory.CreateTempSubdirectory("roughcut-app-").FullName;

    // The private storage folder, known before the app starts (tests can seed files there first).
    public string Root => root;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:Root"] = root }));
        if (services is not null) builder.ConfigureServices(services);
    }

    public async Task CreateOwnerAsync(string email, string password)
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<RoughCutDb>().Database.Migrate();
        var result = await scope.ServiceProvider.GetRequiredService<OwnerBootstrap>().CreateAsync(email, password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors));
    }

    // A browser-like client that has signed in through the real sign-in form.
    public async Task<HttpClient> SignedInClientAsync(string email, string password)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        var response = await client.PostAsync("/Account/SignIn", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["__RequestVerificationToken"] = token,
        }));
        if (response.StatusCode != System.Net.HttpStatusCode.Redirect)
            throw new InvalidOperationException($"Sign-in failed for {email}.");
        return client;
    }

    // Runs code against the app's own database (for seeding test data).
    public void WithDb(Action<RoughCutDb> work)
    {
        using var scope = Services.CreateScope();
        work(scope.ServiceProvider.GetRequiredService<RoughCutDb>());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();   // Windows keeps the database file open otherwise
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }
}
