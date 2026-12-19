using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using RoughCut.Web.Hosting;

var builder = WebApplication.CreateBuilder(args);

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
// FFmpeg and FFprobe that are not configured are looked up on PATH once, when the app starts, so every part of the
// app (Setup, import, transcription, analysis, render) uses the same programs. Installing FFmpeg needs a restart.
builder.Services.AddSingleton(RoughCut.Web.Media.ToolSearch.FromEnvironment());
builder.Services.AddOptions<RoughCut.Web.Media.LocalToolsOptions>()
    .PostConfigure<RoughCut.Web.Media.ToolSearch>((tools, search) => tools.FillFromPath(search));

// FRD §5.1, ADR-0003: Microsoft SQL Server. Local SQL Server Express by default (a database named after the
// private-storage root); ConnectionStrings:RoughCut points elsewhere, such as Azure SQL in cloud mode.
builder.Services.AddDbContext<RoughCut.Web.Data.ApplicationDbContext>((services, options) =>
{
    var storage = services.GetRequiredService<RoughCut.Web.Media.PrivateStorage>();
    Directory.CreateDirectory(storage.Root);
    RoughCut.Web.Data.SqlServerStorage.Use(options, services.GetRequiredService<IConfiguration>().GetConnectionString("RoughCut")
        ?? RoughCut.Web.Data.SqlServerStorage.ConnectionStringFor(storage.Root));
});

builder.Services.AddIdentityCore<IdentityUser>()
    .AddEntityFrameworkStores<RoughCut.Web.Data.ApplicationDbContext>()
    .AddSignInManager();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();

// Typed Network:/Storage:/Owner: options, the single PrivateStorage instance, and (in cloud
// mode) Data Protection keys plus ForwardedHeaders trust. Registered after the Identity cookies
// so its application-cookie configuration (login path, Secure policy) wins. See Hosting/.
builder.AddCutlistHosting();

// FRD §5.3: the whole app is the owner's. Every endpoint needs a signed-in user unless it is
// explicitly marked [AllowAnonymous] (only the sign-in and sign-out actions).
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build());

builder.Services.AddScoped<RoughCut.Web.Data.OwnerBootstrap>();
builder.Services.AddScoped<RoughCut.Web.Data.ProjectList>();
builder.Services.AddScoped<RoughCut.Web.Media.SetupCheck>();
builder.Services.AddSingleton<RoughCut.Web.Controllers.DemoLibrary>();   // public demo projects, read from wwwroot/media/demos

// F-007 background jobs: queue, runner and the single background worker.
builder.Services.AddScoped<RoughCut.Web.Jobs.JobQueue>();
builder.Services.AddScoped<RoughCut.Web.Jobs.JobRunner>();
builder.Services.AddScoped<RoughCut.Web.Jobs.AutoPipeline>();
builder.Services.AddScoped<RoughCut.Web.Jobs.ProgressService>();
builder.Services.AddSingleton<RoughCut.Web.Jobs.ActiveRuns>();   // which jobs are running right now, in this process
// Recorded beside each tool's process ID: only this computer can see its own tools exit, in every network mode.
builder.Services.AddSingleton(new RoughCut.Web.Jobs.ToolHost(Environment.MachineName));
// The worker asks the database for work every second. The hosted demo cannot run jobs (it has no FFmpeg), so
// it sets Jobs:Enabled=false: otherwise the worker would keep a paused cloud database awake and spend its
// free monthly allowance. Locally it is always on.
if (builder.Configuration.GetValue("Jobs:Enabled", true))
    builder.Services.AddHostedService<RoughCut.Web.Jobs.JobWorker>();

// F-008 project deletion and cleanup.
builder.Services.AddScoped<RoughCut.Web.Data.ProjectDeletion>();
builder.Services.AddScoped<RoughCut.Web.Data.StartupCleanup>();

// Free-space reserve before import and render (ERR-003). The FRD leaves the real figure to be measured on
// the target machine; 1 GiB is a team assumption, set Storage:ReserveBytes to change it.
builder.Services.AddSingleton(sp => new RoughCut.Web.Media.DiskSpace(
    sp.GetRequiredService<IOptions<StorageOptions>>().Value.ReserveBytes ?? 1_073_741_824));

// F-002 transcription: the job handler and the owner-facing service.
builder.Services.AddSingleton<RoughCut.Web.Jobs.IJobHandler, RoughCut.Web.Transcription.TranscribeHandler>();
builder.Services.AddScoped<RoughCut.Web.Transcription.TranscriptService>();

// F-004 plan editing and F-005 approval.
builder.Services.AddScoped<RoughCut.Web.Plans.PlanService>();
// The review and Download screens' project: owned, Ready and Active, with its plan, transcript and sections.
builder.Services.AddScoped<RoughCut.Web.Plans.ProjectReviews>();

// F-006 render and export.
builder.Services.AddSingleton<RoughCut.Web.Jobs.IJobHandler, RoughCut.Web.Rendering.RenderHandler>();
builder.Services.AddScoped<RoughCut.Web.Rendering.ExportService>();

// F-003 suggestions: confirmed sections and the analysis request.
builder.Services.AddScoped<RoughCut.Web.Analysis.SectionService>();
builder.Services.AddScoped<RoughCut.Web.Analysis.AnalysisService>();
builder.Services.AddSingleton<RoughCut.Web.Jobs.IJobHandler, RoughCut.Web.Analysis.AnalysisHandler>();



// F-001 import: ffprobe runner, the normalize job handler and the import service.
builder.Services.AddSingleton<RoughCut.Web.Media.MediaProbe>();
builder.Services.AddSingleton<RoughCut.Web.Jobs.IJobHandler, RoughCut.Web.Media.NormalizeHandler>();
builder.Services.AddScoped<RoughCut.Web.Media.ImportService>();



var app = builder.Build();



// Optional first account from the command line (FRD §5.3; the Create account page also works locally):  dotnet run --project src/RoughCut.Web -- create-owner owner
if (args is ["create-owner", var ownerName, ..])
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<RoughCut.Web.Data.ApplicationDbContext>().Database.Migrate();
    Console.Write("Password for the owner account: ");
    var result = await scope.ServiceProvider.GetRequiredService<RoughCut.Web.Data.OwnerBootstrap>()
        .CreateAsync(ownerName, ReadPassword());
    Console.WriteLine(result.Succeeded
        ? $"Owner account created for {ownerName}."
        : "Not created: " + string.Join(" ", result.Errors));
    Environment.ExitCode = result.Succeeded ? 0 : 1;
    return;
}

app.UseCutlistHosting();

// Serve sample media (wwwroot/media) directly from disk with full HTTP Range support via
// StaticFileMiddleware (excluded from MapStaticAssets in RoughCut.Web.csproj). Unmatched
// /media paths terminate with 404 instead of falling through to the auth fallback (302 SignIn).
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/media"),
    branch =>
    {
        branch.UseStaticFiles();
        branch.Run(context =>
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        });
    });

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseRouting();

// A paused cloud database gives the waking page, never an error (Hosting/DatabaseGate): the catcher wraps
// authentication, and the gate runs only for requests that are allowed through and need the database.
app.UseDatabaseSleepCatcher();
app.UseAuthentication();
app.UseAuthorization();
app.UseDatabaseGate();

// Lightweight probe for Azure App Service health checks and uptime monitors. It never touches the database,
// so pinging it keeps the app loaded without waking a paused database.
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" })).AllowAnonymous()
    .WithMetadata(new WithoutDatabaseAttribute());


// Static files are not owner data: the sign-in page needs its stylesheet and fonts before sign-in.
app.MapStaticAssets().AllowAnonymous().WithMetadata(new WithoutDatabaseAttribute());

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
