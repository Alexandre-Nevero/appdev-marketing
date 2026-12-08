using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// Cloud hosts opt out of the owner-local loopback gate with Network:LoopbackOnly=false.
var loopbackOnly = builder.Configuration.GetValue("Network:LoopbackOnly", true);

// The build output keeps the compressed .css/.svg/.js variants (and the endpoints manifest) under
// obj/Debug/net10.0/compressed, and only Development loads that manifest by default. A browser sends
// "Accept-Encoding: gzip, deflate, br" in every environment, so map the endpoint without the files
// behind it and the response is 200 OK with zero bytes and no content type. Load the manifest in
// every environment; a published app has no manifest and keeps serving the plain files from wwwroot.
builder.WebHost.UseStaticWebAssets();

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.Configure<RoughCut.Web.Media.LocalToolsOptions>(

builder.Configuration.GetSection(RoughCut.Web.Media.LocalToolsOptions.Section));
builder.Services.AddSingleton(_ => new RoughCut.Web.Media.PrivateStorage(
    builder.Configuration["Storage:Root"] ?? "App_Data",
    builder.Environment.ContentRootPath,
    builder.Environment.WebRootPath));

// FRD §5.1: SQLite database file inside private storage, never under wwwroot.
builder.Services.AddDbContext<RoughCut.Web.Data.RoughCutDb>((services, options) =>
{
    var storage = services.GetRequiredService<RoughCut.Web.Media.PrivateStorage>();
    Directory.CreateDirectory(storage.Root);
    options.UseSqlite($"Data Source={Path.Combine(storage.Root, "roughcut.db")}")
        .AddInterceptors(new RoughCut.Web.Data.SqliteBusyTimeout());   // wait for a busy database, do not fail
});

builder.Services.AddIdentityCore<IdentityUser>()
    .AddEntityFrameworkStores<RoughCut.Web.Data.RoughCutDb>()
    .AddSignInManager();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(cookie =>
{
    cookie.LoginPath = "/Account/SignIn";
    cookie.Cookie.HttpOnly = true;                     // page scripts cannot read the sign-in cookie
    cookie.Cookie.SameSite = SameSiteMode.Strict;      // other sites cannot send it along
    // Local http needs SameAsRequest; cloud requests are always https at the browser.
    cookie.Cookie.SecurePolicy = loopbackOnly ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
if (!loopbackOnly)
{
    // Behind Render/Azure the app is reached through a reverse proxy, and its disk is fresh per
    // container: keep Data Protection keys somewhere the non-root container user can write.
    var storageRoot = new RoughCut.Web.Media.PrivateStorage(
        builder.Configuration["Storage:Root"] ?? "App_Data",
        builder.Environment.ContentRootPath,
        builder.Environment.WebRootPath).Root;
    var keysDir = Path.Combine(storageRoot, "keys");
    Directory.CreateDirectory(keysDir);
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(keysDir));

    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        // The proxy is the platform's, not ours: drop the loopback-only trust list.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

// FRD §5.3: the whole app is the owner's. Every endpoint needs a signed-in user unless it is
// explicitly marked [AllowAnonymous] (only the sign-in and sign-out actions).
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build());

builder.Services.AddScoped<RoughCut.Web.Data.OwnerBootstrap>();
builder.Services.AddScoped<RoughCut.Web.Data.ProjectList>();
builder.Services.AddScoped<RoughCut.Web.Media.SetupCheck>();

// F-007 background jobs: queue, runner and the single background worker.
builder.Services.AddScoped<RoughCut.Web.Jobs.JobQueue>();
builder.Services.AddScoped<RoughCut.Web.Jobs.JobRunner>();
builder.Services.AddSingleton<RoughCut.Web.Jobs.ActiveRuns>();   // which jobs are running right now, in this process
builder.Services.AddHostedService<RoughCut.Web.Jobs.JobWorker>();

// F-008 project deletion and cleanup.
builder.Services.AddScoped<RoughCut.Web.Data.ProjectDeletion>();
builder.Services.AddScoped<RoughCut.Web.Data.StartupCleanup>();

// Free-space reserve before import and render (ERR-003). The FRD leaves the real figure to be measured on
// the target machine; 1 GiB is a team assumption, set Storage:ReserveBytes to change it.
builder.Services.AddSingleton(new RoughCut.Web.Media.DiskSpace(
    builder.Configuration.GetValue<long?>("Storage:ReserveBytes") ?? 1_073_741_824));

// F-002 transcription: the job handler and the owner-facing service.
builder.Services.AddSingleton<RoughCut.Web.Jobs.IJobHandler, RoughCut.Web.Transcription.TranscribeHandler>();
builder.Services.AddScoped<RoughCut.Web.Transcription.TranscriptService>();

// F-004 plan editing and F-005 approval.
builder.Services.AddScoped<RoughCut.Web.Plans.PlanService>();

// F-006 render and export.
builder.Services.AddSingleton<RoughCut.Web.Jobs.IJobHandler, RoughCut.Web.Rendering.RenderHandler>();
builder.Services.AddScoped<RoughCut.Web.Rendering.ExportService>();

// F-003 suggestions: confirmed sections and the analysis request.
builder.Services.AddScoped<RoughCut.Web.Analysis.SectionService>();
builder.Services.AddScoped<RoughCut.Web.Analysis.AnalysisService>();
builder.Services.AddSingleton<RoughCut.Web.Jobs.IJobHandler, RoughCut.Web.Analysis.AnalysisHandler>();



// F-001 import: ffprobe runner and the import service.
builder.Services.AddSingleton<RoughCut.Web.Media.MediaProbe>();
builder.Services.AddScoped<RoughCut.Web.Media.ImportService>();



var app = builder.Build();


// One-time setup, no sign-up page (FRD §5.3):  dotnet run --project src/RoughCut.Web -- create-owner owner
if (args is ["create-owner", var ownerName, ..])
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<RoughCut.Web.Data.RoughCutDb>().Database.Migrate();
    Console.Write("Password for the owner account: ");
    var result = await scope.ServiceProvider.GetRequiredService<RoughCut.Web.Data.OwnerBootstrap>()
        .CreateAsync(ownerName, ReadPassword());
    Console.WriteLine(result.Succeeded
        ? $"Owner account created for {ownerName}."
        : "Not created: " + string.Join(" ", result.Errors));
    Environment.ExitCode = result.Succeeded ? 0 : 1;
    return;
}

// Cloud containers start with an empty disk: migrate once, then seed the owner if the host asks.
// Opt-in only (Storage:AutoMigrate), and the password is never logged.
if (app.Configuration.GetValue("Storage:AutoMigrate", false))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<RoughCut.Web.Data.RoughCutDb>();
    await db.Database.MigrateAsync();

    var seedUser = app.Configuration["Owner:SeedUsername"];
    var seedPass = app.Configuration["Owner:SeedPassword"];
    if (!loopbackOnly && !string.IsNullOrWhiteSpace(seedUser) && !string.IsNullOrWhiteSpace(seedPass)
        && !await db.Users.AnyAsync())
    {
        var bootstrap = scope.ServiceProvider.GetRequiredService<RoughCut.Web.Data.OwnerBootstrap>();
        var seeded = await bootstrap.CreateAsync(seedUser, seedPass);
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("OwnerSeed");
        if (seeded.Succeeded)
            logger.LogInformation("Seeded initial owner account '{UserName}'.", seedUser.Trim());
        else
            logger.LogWarning("Could not seed initial owner account '{UserName}': {Errors}",
                seedUser.Trim(), string.Join(" ", seeded.Errors));
    }
}


if (loopbackOnly)
{
    // FRD §5.3: owner-local on loopback only. Refuse callers on other machines, even if the app
    // is bound to 0.0.0.0. In-process callers (like the test server) have no address, so they pass.
    app.Use((context, next) =>
    {
        if (context.Connection.RemoteIpAddress is { } ip && !System.Net.IPAddress.IsLoopback(ip))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        return next(context);
    });
}
else
{
    // The platform proxy terminates TLS and connects over HTTP: read the real scheme and client.
    app.UseForwardedHeaders();
}


// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

if (loopbackOnly)
{
    app.UseHttpsRedirection();
}
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// Lightweight probe for Render and Azure App Service health checks.
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" })).AllowAnonymous();


// Static files are not owner data: the sign-in page needs its stylesheet and fonts before sign-in.
app.MapStaticAssets().AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Landing}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();


// Reads a password without showing it. Piped input (scripts) is read as one plain line.
static string ReadPassword()
{
    if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
    var password = new System.Text.StringBuilder();
    for (var key = Console.ReadKey(intercept: true); key.Key != ConsoleKey.Enter; key = Console.ReadKey(intercept: true))
    {
        if (key.Key == ConsoleKey.Backspace) { if (password.Length > 0) password.Length--; }
        else if (!char.IsControl(key.KeyChar)) password.Append(key.KeyChar);
    }
    Console.WriteLine();
    return password.ToString();
}

