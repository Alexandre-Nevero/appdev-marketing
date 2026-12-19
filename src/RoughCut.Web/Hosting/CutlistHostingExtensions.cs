using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Media;

namespace RoughCut.Web.Hosting;

public static class CutlistHostingExtensions
{
    // Registers the typed Network:/Storage:/Owner: options, the single PrivateStorage
    // instance, the application cookie policy, and (in cloud mode) Data Protection key
    // persistence plus ForwardedHeaders trust. Binding is deliberately lazy: Configure
    // actions run when the options are first resolved, after the host is built, so
    // configuration sources added by the host builder are included.
    public static WebApplicationBuilder AddCutlistHosting(this WebApplicationBuilder builder)
    {
        var services = builder.Services;

        services.Configure<NetworkOptions>(options =>
        {
            var bound = NetworkOptions.Bind(builder.Configuration);
            options.LoopbackOnly = bound.LoopbackOnly;
            options.KnownProxies = bound.KnownProxies;
            options.KnownNetworks = bound.KnownNetworks;
            options.ForwardLimit = bound.ForwardLimit;
        });
        services.Configure<StorageOptions>(options =>
        {
            var bound = StorageOptions.Bind(builder.Configuration);
            options.Root = bound.Root;
            options.AutoMigrate = bound.AutoMigrate;
            options.ReserveBytes = bound.ReserveBytes;
        });
        services.Configure<OwnerSeedOptions>(options =>
        {
            var bound = OwnerSeedOptions.Bind(builder.Configuration);
            options.SeedUsername = bound.SeedUsername;
            options.SeedPassword = bound.SeedPassword;
        });

        // Constructed once, on first resolution; every consumer shares this instance.
        services.AddSingleton(sp => new PrivateStorage(
            sp.GetRequiredService<IOptions<StorageOptions>>().Value.Root ?? "App_Data",
            builder.Environment.ContentRootPath,
            builder.Environment.WebRootPath));

        // The database is made ready the first time something needs it (DatabaseGate, the job worker), never at
        // start-up: the app answers at once, and a visitor who only sees public pages never wakes a paused cloud
        // database. With Storage:AutoMigrate (cloud) it is woken, created or migrated and the owner seeded; locally,
        // where create-owner creates it, an existing database is brought up to date for this version of Cutlist.
        services.AddSingleton(sp => new DatabaseReadiness(
            sp.GetRequiredService<IOptions<StorageOptions>>().Value.AutoMigrate
                ? cancellation => PrepareDatabaseAsync(sp, cancellation)
                : cancellation => UpgradeExistingDatabaseAsync(sp, cancellation),
            sp.GetRequiredService<ILogger<DatabaseReadiness>>(),
            sp.GetRequiredService<Microsoft.Extensions.Hosting.IHostApplicationLifetime>().ApplicationStopping));

        services.ConfigureApplicationCookie(cookie =>
        {
            // Identity re-checks a sign-in cookie against the database now and then. Skip that on pages that use no
            // database, and while it is not ready yet: those requests never read owner data (DatabaseGate stops the
            // ones that would), and the check runs again on the next request that does.
            var validate = cookie.Events.OnValidatePrincipal;
            cookie.Events.OnValidatePrincipal = context =>
                context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<WithoutDatabaseAttribute>() is not null
                || !context.HttpContext.RequestServices.GetRequiredService<DatabaseReadiness>().IsReady
                    ? Task.CompletedTask
                    : validate(context);

            var network = NetworkOptions.Bind(builder.Configuration);
            cookie.LoginPath = "/Account/SignIn";
            cookie.Cookie.HttpOnly = true;                     // page scripts cannot read the sign-in cookie
            cookie.Cookie.SameSite = SameSiteMode.Strict;      // other sites cannot send it along
            // Local http needs SameAsRequest; cloud requests are always https at the browser.
            cookie.Cookie.SecurePolicy = network.LoopbackOnly
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            if (!network.LoopbackOnly)
            {
                // Without a trusted proxy the app sees the proxy's plain http, never the browser's https, so the
                // default absolute sign-in address would be http://. A path-only Location keeps the browser on the
                // scheme and host it used; forwarded headers are still believed only from a known proxy.
                cookie.Events.OnRedirectToLogin = context =>
                {
                    var target = new Uri(context.RedirectUri, UriKind.RelativeOrAbsolute);
                    var local = target.IsAbsoluteUri ? target.PathAndQuery : context.RedirectUri;
                    if (IsAjax(context.Request))
                    {
                        context.Response.Headers.Location = local;
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    }
                    else
                    {
                        context.Response.Redirect(local);
                    }
                    return Task.CompletedTask;
                };
            }
        });

        services.AddDataProtection();
        // Behind Render/Azure the app is reached through a reverse proxy, and its disk is fresh per
        // container: in cloud mode keep Data Protection keys under the singleton storage root,
        // somewhere the non-root container user can write.
        services.AddOptions<KeyManagementOptions>()
            .PostConfigure<PrivateStorage, ILoggerFactory>((options, storage, loggerFactory) =>
            {
                if (NetworkOptions.Bind(builder.Configuration).LoopbackOnly)
                    return;
                var keysDir = Path.Combine(storage.Root, "keys");
                Directory.CreateDirectory(keysDir);
                options.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(keysDir), loggerFactory);
            });

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            var network = NetworkOptions.Bind(builder.Configuration);
            if (network.LoopbackOnly)
                return;

            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // Single platform reverse-proxy hop by default; raise via Network:ForwardLimit if chained.
            options.ForwardLimit = network.ForwardLimit;

            // Forwarded headers are believed only from a known proxy: the loopback defaults plus the configured
            // proxies and networks. Any other caller could otherwise claim to be https or another client address.
            // With neither configured, a platform proxy that is not on loopback is simply not trusted (the request
            // keeps its real scheme and peer address); UseCutlistHosting logs a warning.
            foreach (var proxy in network.KnownProxies)
                options.KnownProxies.Add(IPAddress.Parse(proxy.Trim()));
            foreach (var cidr in network.KnownNetworks)
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(cidr.Trim()));
        });

        return builder;
    }

    // Loopback-only gate and HTTPS redirection locally; forwarded headers behind a cloud proxy.
    public static WebApplication UseCutlistHosting(this WebApplication app)
    {
        var network = app.Services.GetRequiredService<IOptions<NetworkOptions>>().Value;

        if (network.LoopbackOnly)
        {
            // FRD §5.3: owner-local on loopback only. Refuse callers on other machines, even if the app
            // is bound to 0.0.0.0. In-process callers (like the test server) have no address, so they pass.
            app.Use((context, next) =>
            {
                if (context.Connection.RemoteIpAddress is { } ip && !IPAddress.IsLoopback(ip))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                }
                return next(context);
            });
            app.UseHttpsRedirection();
        }
        else
        {
            // The platform proxy terminates TLS and connects over HTTP: read the real scheme and client, from a
            // known proxy only.
            if (network.KnownProxies.Length == 0 && network.KnownNetworks.Length == 0)
                app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Network").LogWarning(
                    "Cloud mode has no Network:KnownProxies or Network:KnownNetworks: forwarded headers are trusted only from loopback. Set the platform proxy's addresses so the https scheme and client address are read.");
            app.UseForwardedHeaders();
            // Every cookie is Secure (the antiforgery cookie included), even while the app sees the proxy's plain
            // http: the browser only ever uses https. Antiforgery's own Always policy would refuse such requests.
            app.UseCookiePolicy(new CookiePolicyOptions { Secure = CookieSecurePolicy.Always });
        }

        return app;
    }

    // Same test the cookie handler uses for script requests: they get 401 with the sign-in address, not a redirect.
    static bool IsAjax(HttpRequest request) =>
        string.Equals(request.Query["X-Requested-With"], "XMLHttpRequest", StringComparison.Ordinal)
        || string.Equals(request.Headers.XRequestedWith, "XMLHttpRequest", StringComparison.Ordinal);

    // Local default: create-owner creates the database. A newer Cutlist applies its database changes to it the first
    // time it is used, so updating needs no extra step; a database that does not exist yet is left to create-owner.
    static async Task UpgradeExistingDatabaseAsync(IServiceProvider services, CancellationToken cancellation)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        if (!await db.Database.CanConnectAsync(cancellation)) return;
        if ((await db.Database.GetPendingMigrationsAsync(cancellation)).Any())
            await db.Database.MigrateAsync(cancellation);
    }

    // Cloud containers start with an empty disk: migrate once, then seed the owner if the host asks. Run by
    // DatabaseReadiness when something first needs the database; opt-in only (Storage:AutoMigrate), in loopback
    // mode too, and the password is never logged.
    static async Task PrepareDatabaseAsync(IServiceProvider services, CancellationToken cancellation)
    {
        var owner = services.GetRequiredService<IOptions<OwnerSeedOptions>>().Value;

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var loggers = scope.ServiceProvider.GetRequiredService<ILoggerFactory>();

        // Migrate (which also creates a missing database), retrying while a paused database resumes.
        await DatabaseWake.WaitAsync(ct => db.Database.MigrateAsync(ct),
            DatabaseWake.IsResuming, maxAttempts: 30, delay: TimeSpan.FromSeconds(5), loggers.CreateLogger("DatabaseWake"),
            cancellation);

        var logger = loggers.CreateLogger("OwnerSeed");
        var seedUser = owner.SeedUsername;
        var seedPass = owner.SeedPassword;
        var hasUser = !string.IsNullOrWhiteSpace(seedUser);
        var hasPass = !string.IsNullOrWhiteSpace(seedPass);

        if (hasUser ^ hasPass)
        {
            logger.LogWarning(
                "Owner seed configuration is incomplete: both Owner:SeedUsername and Owner:SeedPassword must be set to seed the initial owner account.");
            return;
        }
        if (!hasUser || await db.Users.AnyAsync(cancellation))
            return;

        var seeded = await scope.ServiceProvider.GetRequiredService<OwnerBootstrap>()
            .CreateAsync(seedUser!, seedPass!);
        if (seeded.Succeeded)
            logger.LogInformation("Seeded initial owner account '{UserName}'.", seedUser!.Trim());
        else
            logger.LogWarning("Could not seed initial owner account '{UserName}': {Errors}",
                seedUser!.Trim(), string.Join(" ", seeded.Errors));
    }
}
