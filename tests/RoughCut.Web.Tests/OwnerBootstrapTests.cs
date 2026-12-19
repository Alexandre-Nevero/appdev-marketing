using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;

namespace RoughCut.Web.Tests;

// FRD §5.3: "local account bootstrap rather than open registration". Real SQL Server, real Identity.
public sealed class OwnerBootstrapTests : IDisposable
{
    readonly TestDb database = new();
    readonly ServiceProvider services;

    public OwnerBootstrapTests()
    {
        var collection = new ServiceCollection();
        collection.AddLogging();
        collection.AddDbContext<ApplicationDbContext>(o => SqlServerStorage.Use(o, database.ConnectionString));
        collection.AddIdentityCore<IdentityUser>().AddEntityFrameworkStores<ApplicationDbContext>();
        collection.AddScoped<OwnerBootstrap>();
        services = collection.BuildServiceProvider();
        using var scope = services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.Migrate();
    }

    public void Dispose()
    {
        services.Dispose();
        database.Dispose();
    }

    async Task<OwnerBootstrap.Result> Create(string email, string password)
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<OwnerBootstrap>().CreateAsync(email, password);
    }

    int Accounts()
    {
        using var scope = services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.Count();
    }

    [Test]
    public async Task The_first_owner_is_created_and_can_sign_in_with_their_password()
    {
        // Act
        var result = await Create("  owner  ", "Correct-horse-9");

        // Assert
        Assert.That(result.Succeeded, Is.True, string.Join(" ", result.Errors));
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var owner = await users.FindByNameAsync("owner");   // the owner signs in by username; surrounding spaces are trimmed
        Assert.That(owner, Is.Not.Null);
        Assert.That(await users.CheckPasswordAsync(owner, "Correct-horse-9"), Is.True);
        Assert.That(await users.CheckPasswordAsync(owner, "wrong-password"), Is.False);
    }

    [Test]
    public async Task A_second_owner_is_refused()
    {
        // Arrange
        await Create("owner@example.com", "Correct-horse-9");

        // Act
        var second = await Create("someone@example.com", "Another-horse-9");

        // Assert
        Assert.That(second.Succeeded, Is.False);
        Assert.That(Expect.Single(second.Errors), Does.Contain("already exists"));
        Assert.That(Accounts(), Is.EqualTo(1));
    }

    [TestCase("short")]              // too short
    [TestCase("alllowercase-only")]  // no capital letter, no digit
    public async Task A_weak_password_is_refused_and_nothing_is_created(string password)
    {
        // Act
        var result = await Create("owner@example.com", password);

        // Assert
        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.Errors, Is.Not.Empty);
        Assert.That(Accounts(), Is.EqualTo(0));
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task A_blank_owner_name_is_refused(string userName)
    {
        // Act
        var result = await Create(userName, "Correct-horse-9");

        // Assert
        Assert.That(result.Succeeded, Is.False);
        Assert.That(Expect.Single(result.Errors), Does.Contain("owner name"));
        Assert.That(Accounts(), Is.EqualTo(0));
    }

    [Test]
    public void The_app_provides_the_bootstrap()
    {
        using var factory = new TestApp();
        using var scope = factory.Services.CreateScope();

        Assert.That(scope.ServiceProvider.GetRequiredService<OwnerBootstrap>(), Is.Not.Null);
    }
}
