var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.Configure<RoughCut.Web.Media.LocalToolsOptions>(

builder.Configuration.GetSection(RoughCut.Web.Media.LocalToolsOptions.Section));
builder.Services.AddSingleton(_ => new RoughCut.Web.Media.PrivateStorage(
    builder.Configuration["Storage:Root"] ?? "App_Data",
    builder.Environment.ContentRootPath,
    builder.Environment.WebRootPath));

// Development-only demo import; delete with Controllers/DemoImportController.cs when the backend lands.
builder.Services.AddSingleton<RoughCut.Web.Controllers.DemoImports>();

var app = builder.Build();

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
