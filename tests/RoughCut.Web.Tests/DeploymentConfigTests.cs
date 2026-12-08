using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;

namespace RoughCut.Web.Tests;

// Cloud hosting branches used by Render/Azure deployments (Dockerfile, render.yaml, deploy-azure.yml):
// loopback gate opt-out, /healthz probe, startup migration and idempotent owner seeding.
public sealed class DeploymentConfigTests
{
    const string SeedUser = "cloudowner";
    const string SeedPassword = "Correct-horse-9";

    [Fact]
    public async Task Healthz_returns_ok_without_sign_in()
    {
        using var app = new TestApp();
        using var client = app.CreateClient();

        var response = await client.GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"ok\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Cloud_mode_allows_remote_requests_to_public_demo_and_healthz()
    {
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, remoteIp: "203.0.113.7");
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        foreach (var path in new[] { "/", "/demo", "/healthz" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Host = "cutlist.onrender.com";
            using var response = await client.SendAsync(request);

            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} returned {(int)response.StatusCode}");
        }
    }

    [Fact]
    public async Task Cloud_mode_still_requires_sign_in_for_owner_routes()
    {
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, remoteIp: "203.0.113.7");
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        foreach (var path in new[] { "/Projects", "/Setup" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Host = "cutlist.onrender.com";
            using var response = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            var location = response.Headers.Location!;
            Assert.Equal("/Account/SignIn", location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString);
        }
    }

    [Fact]
    public async Task Cloud_mode_uses_the_forwarded_https_scheme()
    {
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, remoteIp: "203.0.113.7");
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/Projects");
        request.Headers.Host = "cutlist.onrender.com";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("https", response.Headers.Location?.Scheme);
    }

    [Fact]
    public async Task AutoMigrate_and_owner_seed_creates_owner_once_and_allows_sign_in()
    {
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, settings: Seed);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using (var scope = app.Services.CreateScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<RoughCutDb>().Users.CountAsync());

        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        using var response = await client.PostAsync("/Account/SignIn", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = SeedUser,
            ["Password"] = SeedPassword,
            ["__RequestVerificationToken"] = token,
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Projects", response.Headers.Location?.OriginalString);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Identity.Application="));
    }

    [Fact]
    public async Task AutoMigrate_and_owner_seed_is_idempotent_when_owner_already_exists()
    {
        using var root = new TempRoot();

        using (var first = CloudApp(root.Path, settings: Seed))
        using (var client = first.CreateClient())
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);

        SqliteConnection.ClearAllPools();   // Windows keeps the database file open otherwise

        using (var second = CloudApp(root.Path, settings: Seed))
        using (var client = second.CreateClient())
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz")).StatusCode);
            using var scope = second.Services.CreateScope();
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<RoughCutDb>().Users.CountAsync());
        }
    }

    static Dictionary<string, string?> Seed => new()
    {
        ["Owner:SeedUsername"] = SeedUser,
        ["Owner:SeedPassword"] = SeedPassword,
    };

    // A factory configured like the cloud hosts: loopback gate off, any host accepted, startup migration on.
    static WebApplicationFactory<Program> CloudApp(string root, string? remoteIp = null,
        Dictionary<string, string?>? settings = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Storage:Root"] = root,
            ["Network:LoopbackOnly"] = "false",
            ["AllowedHosts"] = "*",
            ["Storage:AutoMigrate"] = "true",
        };
        foreach (var (key, value) in settings ?? [])
            values[key] = value;

        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Test");
            foreach (var (key, value) in values)
                builder.UseSetting(key, value);   // like a deployment environment variable: read at builder time
            if (remoteIp is not null)
                builder.ConfigureServices(services =>
                    services.AddSingleton<IStartupFilter>(new RemoteAddress(IPAddress.Parse(remoteIp))));
        });
    }

    // The in-memory test server has no real network connection, so this pretends the
    // request came from the given IP address before the app sees it.
    sealed class RemoteAddress(IPAddress ip) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((HttpContext context, RequestDelegate call) =>
            {
                context.Connection.RemoteIpAddress = ip;
                return call(context);
            });
            next(app);
        };
    }

    // Per-test private storage. Disposed after the app, so SQLite pools are cleared before deletion.
    sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("roughcut-deploy-test-").FullName;

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(Path, recursive: true); } catch (IOException) { }
        }
    }
}
