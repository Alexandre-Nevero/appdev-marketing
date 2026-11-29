using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;

namespace RoughCut.Web.Tests;

// The whole app with its own temporary private storage and database, so tests never touch App_Data.
public sealed class TestApp : WebApplicationFactory<Program>
{
    readonly string root = Directory.CreateTempSubdirectory("roughcut-app-").FullName;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:Root"] = root }));
    }

    public async Task CreateOwnerAsync(string email, string password)
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<RoughCutDb>().Database.Migrate();
        var result = await scope.ServiceProvider.GetRequiredService<OwnerBootstrap>().CreateAsync(email, password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();   // Windows keeps the database file open otherwise
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }
}
