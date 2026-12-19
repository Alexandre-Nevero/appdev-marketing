using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RoughCut.Web.Hosting;

namespace RoughCut.Web.Tests;

// A sleeping cloud database never turns into an error page, public pages never wait for it, and only a request
// that needs it wakes it (Hosting/DatabaseReadiness, Hosting/DatabaseGate).
public sealed class DatabaseGateTests
{
    sealed class PausedException : Exception;

    sealed class ManualTime : TimeProvider
    {
        DateTimeOffset now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan by) => now += by;
    }

    static DatabaseReadiness Readiness(Func<CancellationToken, Task> prepare, TimeProvider? time = null) =>
        new(prepare, NullLogger<DatabaseReadiness>.Instance, time: time);

    // A database that never finishes waking, counting how often something tried to wake it.
    sealed class Sleeper
    {
        int calls;
        public int Calls => calls;
        public DatabaseReadiness Readiness { get; }
        public Sleeper(Func<Task>? wake = null) =>
            Readiness = DatabaseGateTests.Readiness(_ =>
            {
                Interlocked.Increment(ref calls);
                return wake?.Invoke() ?? new TaskCompletionSource().Task;
            });
    }

    [Test]
    public async Task Without_a_start_up_step_the_database_is_ready_at_once()
    {
        // Arrange
        var readiness = new DatabaseReadiness(null, NullLogger<DatabaseReadiness>.Instance);

        // Act and assert
        Assert.That(readiness.IsReady, Is.True);
        Assert.That(readiness.WakeAsync().IsCompleted, Is.True);
        Assert.That(await readiness.WaitReadyAsync(TimeSpan.Zero, CancellationToken.None), Is.True);
    }

    [Test]
    public async Task Waking_runs_the_start_up_step_once_however_many_ask()
    {
        var calls = 0;
        var release = new TaskCompletionSource();
        var readiness = Readiness(async _ => { Interlocked.Increment(ref calls); await release.Task; });
        Assert.That(readiness.State, Is.EqualTo(DatabaseState.Asleep));

        var first = readiness.WakeAsync();
        var second = readiness.WakeAsync();
        Assert.That(await readiness.WaitReadyAsync(TimeSpan.FromMilliseconds(50), CancellationToken.None), Is.False);
        Assert.That(readiness.State, Is.EqualTo(DatabaseState.Waking));

        release.SetResult();
        await Task.WhenAll(first, second);
        Assert.That(readiness.IsReady, Is.True);
        await readiness.WakeAsync();
        Assert.That(calls, Is.EqualTo(1), "one attempt for both callers, and none once ready");
    }

    [Test]
    public async Task A_failed_wake_is_tried_again_only_after_a_minute()
    {
        var time = new ManualTime();
        var calls = 0;
        var fail = true;
        var readiness = Readiness(_ =>
        {
            calls++;
            return fail ? Task.FromException(new PausedException()) : Task.CompletedTask;
        }, time);

        await readiness.WakeAsync();
        Assert.That(readiness.State, Is.EqualTo(DatabaseState.Unavailable));
        await readiness.WakeAsync();
        Assert.That(calls, Is.EqualTo(1), "no new attempt within the minute");

        time.Advance(DatabaseReadiness.RetryAfterFailure + TimeSpan.FromSeconds(1));
        fail = false;
        await readiness.WakeAsync();
        Assert.That(calls, Is.EqualTo(2));
        Assert.That(readiness.IsReady, Is.True);
    }

    [Test]
    public async Task Public_pages_answer_while_the_database_sleeps_and_never_wake_it()
    {
        var sleeper = new Sleeper();
        using var root = new Root();
        using var app = App(root.Path, sleeper.Readiness);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        foreach (var path in new[] { "/", "/demo", "/demo/source", "/healthz", "/Account/SignIn", "/css/cl.css", "/media/sample/sample.jpg" })
            Assert.That((await client.GetAsync(path)).StatusCode, Is.EqualTo(HttpStatusCode.OK), path);

        // An owner page asks a stranger to sign in, which needs no database either: crawlers never wake it.
        using var projects = await client.GetAsync("/Projects");
        Assert.That(projects.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        Assert.That(sleeper.Calls, Is.Zero);
        Assert.That(sleeper.Readiness.State, Is.EqualTo(DatabaseState.Asleep));
    }

    [Test]
    public async Task Signing_in_while_the_database_sleeps_wakes_it_and_shows_the_waking_page()
    {
        // Arrange
        var sleeper = new Sleeper();
        using var root = new Root();
        using var app = App(root.Path, sleeper.Readiness);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        using var response = await PostSignInAsync(client);
        var html = await response.Content.ReadAsStringAsync();

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(response.Headers.RetryAfter?.Delta, Is.EqualTo(TimeSpan.FromSeconds(10)));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        Assert.That(html, Does.Contain("Cutlist is waking up"));
        // A form post cannot be repeated by a reload: no automatic reload, a way back instead.
        Assert.That(html, Does.Not.Contain("http-equiv=\"refresh\""));
        Assert.That(html, Does.Contain(">Go back<"));
        Assert.That(sleeper.Calls, Is.EqualTo(1));
        Assert.That(sleeper.Readiness.State, Is.EqualTo(DatabaseState.Waking));
    }

    [Test]
    public async Task A_database_that_cannot_be_reached_says_sign_in_is_unavailable()
    {
        // Arrange
        var sleeper = new Sleeper(() => Task.FromException(new PausedException()));
        using var root = new Root();
        using var app = App(root.Path, sleeper.Readiness);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // Act
        using var response = await PostSignInAsync(client);
        var html = await response.Content.ReadAsStringAsync();

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(response.Headers.RetryAfter?.Delta, Is.EqualTo(TimeSpan.FromSeconds(60)));
        Assert.That(html, Does.Contain("Sign-in is unavailable right now"));
        Assert.That(html, Does.Contain("The sample still works"));
    }

    [Test]
    public async Task Starting_to_fill_in_the_sign_in_form_wakes_the_database()
    {
        // Arrange
        var sleeper = new Sleeper();
        using var root = new Root();
        using var app = App(root.Path, sleeper.Readiness);
        using var client = app.CreateClient();

        // Act
        var signIn = await client.GetStringAsync("/Account/SignIn");
        using var wakeRequest = new HttpRequestMessage(HttpMethod.Post, "/Account/Wake");
        wakeRequest.Headers.Add("RequestVerificationToken", new HtmlParser().ParseDocument(signIn).QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!);
        using var wake = await client.SendAsync(wakeRequest);

        // Assert
        Assert.That(signIn, Does.Contain("fetch('/Account/Wake'"));
        Assert.That(signIn, Does.Contain("'RequestVerificationToken'"));
        Assert.That(wake.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(sleeper.Calls, Is.EqualTo(1));
    }

    // Another site can post to the sign-in endpoints, but without the page's token it cannot wake the database.
    [TestCase("/Account/Wake")]
    [TestCase("/Account/SignIn")]
    public async Task A_cross_site_post_without_a_token_does_not_wake_the_database(string path)
    {
        // Arrange
        var sleeper = new Sleeper();
        using var root = new Root();
        using var app = App(root.Path, sleeper.Readiness);
        using var client = app.CreateClient();

        // Act
        using var response = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = "owner",
            ["Password"] = "Correct-horse-9",
        }));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(sleeper.Calls, Is.EqualTo(0));
    }

    [Test]
    public async Task A_database_that_paused_again_gives_the_waking_page_that_reloads_itself()
    {
        using var root = new Root();
        using var app = App(root.Path, new DatabaseReadiness(null, NullLogger<DatabaseReadiness>.Instance));
        var run = SleepCatcher(app, _ => throw new PausedException());
        using var scope = app.Services.CreateScope();
        var context = Request(scope, HttpMethods.Get, "/Projects", "?view=all");

        await run(context);

        var html = Body(context);
        Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status503ServiceUnavailable));
        Assert.That(context.Response.Headers.RetryAfter.ToString(), Is.EqualTo("10"));
        Assert.That(html, Does.Contain("Cutlist is waking up"));
        var page = new HtmlParser().ParseDocument(html);
        Assert.That(page.QuerySelector("meta[http-equiv=refresh]")?.GetAttribute("content"), Is.EqualTo("10"));
        Assert.That(page.QuerySelectorAll("a").Select(a => a.GetAttribute("href")), Does.Contain("/Projects?view=all"));
    }

    [Test]
    public void Other_errors_still_reach_the_error_page()
    {
        using var root = new Root();
        using var app = App(root.Path, new DatabaseReadiness(null, NullLogger<DatabaseReadiness>.Instance));
        var run = SleepCatcher(app, _ => throw new InvalidOperationException("not a paused database"));
        using var scope = app.Services.CreateScope();

        Assert.ThrowsAsync<InvalidOperationException>(() => run(Request(scope, HttpMethods.Get, "/Projects", "")));
    }

    // Updating Cutlist needs no extra step: a local database made by an older version (here: only the first migration)
    // is brought up to date the first time the app needs it.
    [Test]
    public async Task An_existing_local_database_from_an_older_version_is_brought_up_to_date()
    {
        using var app = new TestApp();
        var options = TestDb.OptionsFor(RoughCut.Web.Data.SqlServerStorage.ConnectionStringFor(app.Root));
        await using (var old = new RoughCut.Web.Data.ApplicationDbContext(options))
        {
            await Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(old)
                .MigrateAsync("20261212124151_InitialCreate");
            Assert.That(await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.GetPendingMigrationsAsync(old.Database), Is.Not.Empty);
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await app.Services.GetRequiredService<DatabaseReadiness>().EnsureReadyAsync(timeout.Token);

        await using var db = new RoughCut.Web.Data.ApplicationDbContext(options);
        Assert.That(await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.GetPendingMigrationsAsync(db.Database), Is.Empty);
    }

    // Local mode with a stand-in readiness and the job worker off, so only a request can wake the database.
    static WebApplicationFactory<Program> App(string root, DatabaseReadiness readiness) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Test");
            builder.UseSetting("Storage:Root", root);
            builder.UseSetting("Jobs:Enabled", "false");
            builder.ConfigureServices(services => services.AddSingleton(readiness));
        });

    static async Task<HttpResponseMessage> PostSignInAsync(HttpClient client)
    {
        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Account/SignIn"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        return await client.PostAsync("/Account/SignIn", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserName"] = "owner",
            ["Password"] = "Correct-horse-9",
            ["__RequestVerificationToken"] = token,
        }));
    }

    // The catcher in front of an endpoint that fails, with the app's own services (views, options).
    static RequestDelegate SleepCatcher(WebApplicationFactory<Program> app, RequestDelegate endpoint)
    {
        var pipeline = new ApplicationBuilder(app.Services);
        pipeline.UseDatabaseSleepCatcher(error => error is PausedException);
        pipeline.Run(endpoint);
        return pipeline.Build();
    }

    static DefaultHttpContext Request(IServiceScope scope, string method, string path, string query)
    {
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        context.Response.Body = new MemoryStream();
        return context;
    }

    static string Body(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return new StreamReader(context.Response.Body).ReadToEnd();
    }

    sealed class Root : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("roughcut-gate-").FullName;

        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); } catch (IOException) { }
        }
    }
}
