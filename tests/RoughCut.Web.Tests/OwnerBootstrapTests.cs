using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;

namespace RoughCut.Web.Tests;

// FRD §5.3: "local account bootstrap rather than open registration". Real SQLite, real Identity.
public sealed class OwnerBootstrapTests : IDisposable
{
    readonly SqliteConnection connection = new("Data Source=:memory:");
    readonly ServiceProvider services;

    public OwnerBootstrapTests()
    {
        connection.Open();
        var collection = new ServiceCollection();
        collection.AddLogging();
        collection.AddDbContext<RoughCutDb>(o => o.UseSqlite(connection));
        collection.AddIdentityCore<IdentityUser>().AddEntityFrameworkStores<RoughCutDb>();
        collection.AddScoped<OwnerBootstrap>();
        services = collection.BuildServiceProvider();
        using var scope = services.CreateScope();
        scope.ServiceProvider.GetRequiredService<RoughCutDb>().Database.Migrate();
    }

    public void Dispose()
    {
        services.Dispose();
        connection.Dispose();
    }

    async Task<OwnerBootstrap.Result> Create(string email, string password)
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<OwnerBootstrap>().CreateAsync(email, password);
    }

    int Accounts()
    {
        using var scope = services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<RoughCutDb>().Users.Count();
    }

    [Fact]
    public async Task The_first_owner_is_created_and_can_sign_in_with_their_password()
    {
        var result = await Create("owner@example.com", "Correct-horse-9");

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var owner = await users.FindByEmailAsync("owner@example.com");
        Assert.NotNull(owner);
        Assert.True(await users.CheckPasswordAsync(owner, "Correct-horse-9"));
        Assert.False(await users.CheckPasswordAsync(owner, "wrong-password"));
    }

    [Fact]
    public async Task A_second_owner_is_refused()
    {
        await Create("owner@example.com", "Correct-horse-9");

        var second = await Create("someone@example.com", "Another-horse-9");

        Assert.False(second.Succeeded);
        Assert.Contains("already exists", Assert.Single(second.Errors));
        Assert.Equal(1, Accounts());
    }

    [Theory]
    [InlineData("short")]              // too short
    [InlineData("alllowercase-only")]  // no capital letter, no digit
    public async Task A_weak_password_is_refused_and_nothing_is_created(string password)
    {
        var result = await Create("owner@example.com", password);

        Assert.False(result.Succeeded);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(0, Accounts());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task Something_that_is_not_an_email_address_is_refused(string email)
    {
        var result = await Create(email, "Correct-horse-9");

        Assert.False(result.Succeeded);
        Assert.Contains("email", Assert.Single(result.Errors));
        Assert.Equal(0, Accounts());
    }

    [Fact]
    public void The_app_provides_the_bootstrap()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Test"));
        using var scope = factory.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<OwnerBootstrap>());
    }
}
