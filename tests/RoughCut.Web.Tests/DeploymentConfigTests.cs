using System.Collections.Concurrent;
using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RoughCut.Web.Data;
using RoughCut.Web.Hosting;

namespace RoughCut.Web.Tests;

// Cloud hosting branches used by the Azure deployment (Dockerfile, deploy-azure.yml):
// loopback gate opt-out, /healthz probe, migration on first use and idempotent owner seeding.
public sealed class DeploymentConfigTests
{
    const string SeedUser = "cloudowner";
    const string SeedPassword = "Correct-horse-9";

    [Test]
    public async Task Healthz_returns_ok_without_sign_in()
    {
        // Arrange
        using var app = new TestApp();
        using var client = app.CreateClient();

        // Act
        var response = await client.GetAsync("/healthz");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("\"ok\""));
    }

    [Test]
    public async Task Cloud_mode_allows_remote_requests_to_public_demo_and_healthz()
    {
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, remoteIp: "203.0.113.7");
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        foreach (var path in new[] { "/", "/demo", "/healthz" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Host = "cutlist.azurewebsites.net";
            using var response = await client.SendAsync(request);

            Assert.That(response.StatusCode == HttpStatusCode.OK, Is.True, $"{path} returned {(int)response.StatusCode}");
        }
    }

    [Test]
    public async Task Cloud_mode_still_requires_sign_in_for_owner_routes()
    {
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, remoteIp: "203.0.113.7");
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        foreach (var path in new[] { "/Projects", "/Setup" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Host = "cutlist.azurewebsites.net";
            using var response = await client.SendAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            var location = response.Headers.Location!;
            Assert.That(location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString.Split('?')[0], Is.EqualTo("/Account/SignIn"));
        }
    }

    // Audit 2026-12 (issue 8): without a configured proxy, a caller that is not on loopback cannot make the app
    // believe it came over https (or from another client address) by sending forwarded headers itself.
    [Test]
    public async Task Cloud_mode_without_known_proxies_ignores_forwarded_headers_from_an_unknown_caller()
    {
        // Arrange
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, remoteIp: "203.0.113.7");
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Projects");
        request.Headers.Host = "cutlist.azurewebsites.net";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "198.51.100.1");
        using var response = await client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Contains("Strict-Transport-Security"), Is.False);   // still plain http: no HSTS
    }

    // 2026-12 final review, finding 5: with no trusted proxy configured, the app sees plain http behind the platform's
    // TLS proxy. Its sign-in redirect must not send the browser to an absolute http:// address: a path-only Location
    // keeps the browser on the https address it used. The antiforgery cookie is Secure regardless, like the sign-in
    // cookie, and forwarded headers from the caller are still not believed.
    [Test]
    public async Task Cloud_mode_without_known_proxies_keeps_the_browser_on_https_and_cookies_secure()
    {
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, remoteIp: "203.0.113.7");
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });

        using var protectedRequest = new HttpRequestMessage(HttpMethod.Get, "/Projects");
        protectedRequest.Headers.Host = "cutlist.azurewebsites.net";
        using var redirect = await client.SendAsync(protectedRequest);

        Assert.That(redirect.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = redirect.Headers.Location!;
        Assert.That(location.IsAbsoluteUri, Is.False, $"Location {location} leaves the browser's own scheme and host");
        Assert.That(location.OriginalString, Is.EqualTo("/Account/SignIn?ReturnUrl=%2FProjects"));
        // Followed by the browser from https://cutlist.azurewebsites.net/Projects, it stays on https.
        Assert.That(new Uri(new Uri("https://cutlist.azurewebsites.net/Projects"), location).AbsoluteUri, Is.EqualTo("https://cutlist.azurewebsites.net/Account/SignIn?ReturnUrl=%2FProjects"));

        using var signInRequest = new HttpRequestMessage(HttpMethod.Get, location.OriginalString);
        signInRequest.Headers.Host = "cutlist.azurewebsites.net";
        using var signIn = await client.SendAsync(signInRequest);

        Assert.That(signIn.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var antiforgery = Expect.Single(signIn.Headers.GetValues("Set-Cookie"), c => c.StartsWith(".AspNetCore.Antiforgery", StringComparison.Ordinal));
        Assert.That(antiforgery, Does.Contain("; secure").IgnoreCase);
        Assert.That(signIn.Headers.Contains("Strict-Transport-Security"), Is.False);   // the request itself was still not https
    }

    [Test]
    public async Task Cloud_mode_uses_the_forwarded_https_scheme_from_a_known_proxy_network()
    {
        // Arrange
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, remoteIp: "10.1.2.3",
            settings: new Dictionary<string, string?> { ["Network:KnownNetworks"] = "10.0.0.0/8" });
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Projects");
        request.Headers.Host = "cutlist.azurewebsites.net";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");
        using var response = await client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Contains("Strict-Transport-Security"), Is.True);   // read as https: HSTS is sent
    }

    [Test]
    public async Task Cloud_mode_persists_data_protection_keys_under_storage_root()
    {
        // Arrange
        using var root = new TempRoot();
        using var app = CloudApp(root.Path);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        // The sign-in page's antiforgery token needs Data Protection, which creates a key file.
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Account/SignIn");
        request.Headers.Host = "cutlist.azurewebsites.net";
        request.Headers.Add("X-Forwarded-Proto", "https");
        using var response = await client.SendAsync(request);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var keysDir = Path.Combine(root.Path, "keys");
        Assert.That(Directory.Exists(keysDir), Is.True, $"Data Protection keys directory missing: {keysDir}");
        Assert.That(Directory.GetFiles(keysDir, "*.xml"), Is.Not.Empty);
    }

    [Test]
    public async Task KnownProxies_restricts_forwarded_header_trust_to_configured_proxies()
    {
        var settings = new Dictionary<string, string?> { ["Network:KnownProxies:0"] = "198.51.100.99" };

        // The immediate peer (203.0.113.7) is not the configured proxy, so its forwarded
        // https scheme is ignored and the request stays plain http.
        using (var root = new TempRoot())
        {
            using var app = CloudApp(root.Path, remoteIp: "203.0.113.7", settings: settings);
            using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

            using var request = new HttpRequestMessage(HttpMethod.Get, "/Projects");
            request.Headers.Host = "cutlist.azurewebsites.net";
            request.Headers.Add("X-Forwarded-Proto", "https");
            request.Headers.Add("X-Forwarded-For", "203.0.113.7");
            using var response = await client.SendAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Contains("Strict-Transport-Security"), Is.False);   // still plain http: no HSTS
        }

        // Control: the configured proxy as immediate peer is trusted, so https is honoured.
        using (var root = new TempRoot())
        {
            using var app = CloudApp(root.Path, remoteIp: "198.51.100.99", settings: settings);
            using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

            using var request = new HttpRequestMessage(HttpMethod.Get, "/Projects");
            request.Headers.Host = "cutlist.azurewebsites.net";
            request.Headers.Add("X-Forwarded-Proto", "https");
            request.Headers.Add("X-Forwarded-For", "203.0.113.7");
            using var response = await client.SendAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Contains("Strict-Transport-Security"), Is.True);   // read as https: HSTS is sent
        }
    }

    [Test]
    public async Task AutoMigrate_and_owner_seed_creates_owner_once_and_allows_sign_in()
    {
        var logs = new CapturingLoggerProvider();
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, settings: Seed, logs: logs);
        // Cookies are handled by hand below, so the Secure flag on the sign-in cookie is asserted as sent.
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
        });
        await PreparedAsync(app);

        using (var scope = app.Services.CreateScope())
            Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.CountAsync(), Is.EqualTo(1));

        HttpRequestMessage CloudRequest(HttpMethod method, string path)
        {
            var request = new HttpRequestMessage(method, path);
            request.Headers.Host = "cutlist.azurewebsites.net";
            request.Headers.Add("X-Forwarded-Proto", "https");
            return request;
        }

        using var signInRequest = CloudRequest(HttpMethod.Get, "/Account/SignIn");
        using var signInPage = await client.SendAsync(signInRequest);
        Assert.That(signInPage.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = new HtmlParser().ParseDocument(await signInPage.Content.ReadAsStringAsync());
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        var antiforgeryCookie = string.Join("; ",
            signInPage.Headers.GetValues("Set-Cookie").Select(CookiePair));

        using var postRequest = CloudRequest(HttpMethod.Post, "/Account/SignIn");
        postRequest.Headers.TryAddWithoutValidation("Cookie", antiforgeryCookie);
        postRequest.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = SeedUser,
            ["Password"] = SeedPassword,
            ["__RequestVerificationToken"] = token,
        });
        using var response = await client.SendAsync(postRequest);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/Projects"));
        var identityCookieHeader = Expect.Single(response.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith(".AspNetCore.Identity.Application="));
        Assert.That(identityCookieHeader, Does.Contain("; secure").IgnoreCase);

        using var followUpRequest = CloudRequest(HttpMethod.Get, "/Projects");
        followUpRequest.Headers.TryAddWithoutValidation("Cookie", CookiePair(identityCookieHeader));
        using var followUp = await client.SendAsync(followUpRequest);
        Assert.That(followUp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Seeding logged (so the capture is not vacuous) without ever logging the password.
        Expect.Some(logs.Messages, message => message.Contains("Seeded initial owner account"));
        Expect.None(logs.Messages, message => message.Contains(SeedPassword));
    }

    [Test]
    public async Task AutoMigrate_seeds_owner_even_with_default_loopback_only()
    {
        using var root = new TempRoot();
        // loopbackOnly: null omits Network:LoopbackOnly entirely, so the default (true) applies.
        using var app = CloudApp(root.Path, settings: Seed, loopbackOnly: null);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await PreparedAsync(app);

        using (var scope = app.Services.CreateScope())
            Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.CountAsync(), Is.EqualTo(1));

        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        using var response = await client.PostAsync("/Account/SignIn", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = SeedUser,
            ["Password"] = SeedPassword,
            ["__RequestVerificationToken"] = token,
        }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/Projects"));
    }

    // Audit 2026-12: a hosted app uploads the recording, so it must never promise "No upload" or
    // "stays on this computer", least of all beside the file picker.
    [Test]
    public async Task A_hosted_app_says_recordings_are_uploaded_to_the_server()
    {
        using var root = new TempRoot();
        using var app = CloudApp(root.Path, settings: Seed);
        // Cookies by hand: in cloud mode every cookie is Secure, which a cookie container never sends to the http test server.
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        await PreparedAsync(app);

        var landing = await client.GetStringAsync("/");
        using var signInPage = await client.GetAsync("/Account/SignIn");
        var signInHtml = await signInPage.Content.ReadAsStringAsync();
        var token = new HtmlParser().ParseDocument(signInHtml)
            .QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        using var signInPost = new HttpRequestMessage(HttpMethod.Post, "/Account/SignIn")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["UserName"] = SeedUser,
                ["Password"] = SeedPassword,
                ["__RequestVerificationToken"] = token,
            }),
        };
        signInPost.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", signInPage.Headers.GetValues("Set-Cookie").Select(CookiePair)));
        using var signedIn = await client.SendAsync(signInPost);
        using var projectsRequest = new HttpRequestMessage(HttpMethod.Get, "/Projects");
        projectsRequest.Headers.TryAddWithoutValidation("Cookie",
            string.Join("; ", signedIn.Headers.GetValues("Set-Cookie").Select(CookiePair)));
        using var projectsResponse = await client.SendAsync(projectsRequest);
        Assert.That(projectsResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var projects = await projectsResponse.Content.ReadAsStringAsync();

        Assert.That(landing, Does.Contain("uploaded to the Cutlist server for processing"));
        Assert.That(signInHtml, Does.Contain("uploaded to and stored on the Cutlist server"));
        Assert.That(projects, Does.Contain("It is uploaded to the Cutlist server for processing."));   // beside the file picker
        foreach (var page in new[] { landing, signInHtml, projects })
        {
            Assert.That(page, Does.Not.Contain("No upload"));
            Assert.That(page, Does.Not.Contain("on this computer"));
        }
    }

    [Test]
    public async Task A_local_app_keeps_its_on_this_computer_promise()
    {
        // Arrange
        using var app = new TestApp();
        using var client = app.CreateClient();

        // Act
        var landing = await client.GetStringAsync("/");

        // Assert
        Assert.That(landing, Does.Contain("Your video is never uploaded."));
        Assert.That(landing, Does.Not.Contain("Cutlist server"));
    }

    [Test]
    public async Task AutoMigrate_with_only_one_seed_setting_logs_a_warning_and_creates_no_owner()
    {
        var logs = new CapturingLoggerProvider();
        using var root = new TempRoot();
        var settings = new Dictionary<string, string?> { ["Owner:SeedUsername"] = SeedUser };
        using var app = CloudApp(root.Path, settings: settings, logs: logs);
        using var client = app.CreateClient();

        Assert.That((await client.GetAsync("/healthz")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await PreparedAsync(app);
        using var scope = app.Services.CreateScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.CountAsync(), Is.EqualTo(0));
        Expect.Some(logs.Messages, message => message.Contains("incomplete"));
        Expect.None(logs.Messages, message => message.Contains(SeedPassword));
    }

    [Test]
    public async Task AutoMigrate_and_owner_seed_is_idempotent_when_owner_already_exists()
    {
        using var root = new TempRoot();

        using (var first = CloudApp(root.Path, settings: Seed))
        using (var client = first.CreateClient())
        {
            Assert.That((await client.GetAsync("/healthz")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
            await PreparedAsync(first);
        }

        using (var second = CloudApp(root.Path, settings: Seed))
        using (var client = second.CreateClient())
        {
            Assert.That((await client.GetAsync("/healthz")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
            await PreparedAsync(second);
            using var scope = second.Services.CreateScope();
            Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.CountAsync(), Is.EqualTo(1));
        }
    }

    // The database is prepared on first use, in the background: wait for it like a page that needs it would.
    static async Task PreparedAsync(WebApplicationFactory<Program> app)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await app.Services.GetRequiredService<DatabaseReadiness>().EnsureReadyAsync(timeout.Token);
    }

    // The hosted demo turns the job worker off (Jobs:Enabled=false), so nothing wakes the database until a page
    // needs it: a visitor who only sees the public pages never wakes a paused cloud database.
    [Test]
    public async Task A_cloud_app_without_the_worker_serves_public_pages_without_waking_the_database()
    {
        using var root = new TempRoot();
        var settings = new Dictionary<string, string?>(Seed) { ["Jobs:Enabled"] = "false" };
        using var app = CloudApp(root.Path, settings: settings);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        foreach (var path in new[] { "/", "/demo", "/healthz", "/Account/SignIn", "/Projects" })
            Assert.That((int)(await client.GetAsync(path)).StatusCode, Is.LessThan(400), path);

        var readiness = app.Services.GetRequiredService<DatabaseReadiness>();
        Assert.That(readiness.State, Is.EqualTo(DatabaseState.Asleep));
        Assert.That(app.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<RoughCut.Web.Jobs.JobWorker>(), Is.Empty);

        // Someone starting to sign in wakes it, and the owner is seeded then.
        // The antiforgery cookie is Secure, so the plain-http test client would not send it back: forward it by hand.
        using var signIn = await client.GetAsync("/Account/SignIn");
        var token = new HtmlParser().ParseDocument(await signIn.Content.ReadAsStringAsync())
            .QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        using var wake = new HttpRequestMessage(HttpMethod.Post, "/Account/Wake");
        wake.Headers.Add("RequestVerificationToken", token);
        wake.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", signIn.Headers.GetValues("Set-Cookie").Select(CookiePair)));
        Assert.That((await client.SendAsync(wake)).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        await PreparedAsync(app);
        using var scope = app.Services.CreateScope();
        Assert.That(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.CountAsync(), Is.EqualTo(1));
    }

    static Dictionary<string, string?> Seed => new()
    {
        ["Owner:SeedUsername"] = SeedUser,
        ["Owner:SeedPassword"] = SeedPassword,
    };

    static string CookiePair(string setCookie) => setCookie.Split(';')[0].Trim();

    // A factory configured like the cloud hosts: loopback gate off, any host accepted, startup migration on.
    // Runs in Production so UseHsts / UseExceptionHandler / production static assets are exercised.
    static WebApplicationFactory<Program> CloudApp(string root, string? remoteIp = null,
        Dictionary<string, string?>? settings = null, CapturingLoggerProvider? logs = null,
        string? loopbackOnly = "false")
    {
        var values = new Dictionary<string, string?>
        {
            ["Storage:Root"] = root,
            ["AllowedHosts"] = "*",
            ["Storage:AutoMigrate"] = "true",
        };
        if (loopbackOnly is not null)
            values["Network:LoopbackOnly"] = loopbackOnly;
        foreach (var (key, value) in settings ?? [])
            values[key] = value;

        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            foreach (var (key, value) in values)
                builder.UseSetting(key, value);   // like a deployment environment variable: read at builder time
            if (logs is not null)
                builder.ConfigureLogging(logging => logging.AddProvider(logs));
            if (remoteIp is not null)
                builder.ConfigureServices(services =>
                    services.AddSingleton<IStartupFilter>(new RemoteAddress(IPAddress.Parse(remoteIp))));
        });
    }

    // Captures formatted log messages so tests can prove the seed password is never logged.
    sealed class CapturingLoggerProvider : ILoggerProvider
    {
        readonly ConcurrentBag<string> messages = [];

        public IReadOnlyCollection<string> Messages => messages;

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(categoryName, this);

        public void Dispose() { }

        sealed class CaptureLogger(string categoryName, CapturingLoggerProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                owner.messages.Add($"{categoryName}: {formatter(state, exception)}");
        }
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

    // Per-test private storage and its SQL Server database. Disposed after the app, so the database is
    // dropped once the app has let go of it.
    sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("roughcut-deploy-test-").FullName;

        public void Dispose()
        {
            TestDb.Drop(SqlServerStorage.ConnectionStringFor(Path));
            try { Directory.Delete(Path, recursive: true); } catch (IOException) { }
        }
    }
}
