using Microsoft.EntityFrameworkCore;
var builder = WebApplication.CreateBuilder(args);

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
    options.UseSqlite($"Data Source={Path.Combine(storage.Root, "roughcut.db")}");
});

// Development-only demo import; delete with Controllers/DemoImportController.cs when the backend lands.
builder.Services.AddSingleton<RoughCut.Web.Controllers.DemoImports>();

var app = builder.Build();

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


// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Projects}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
