using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// Real SQL Server, built by the real migrations: FRD §5.1, §6.3 and §4.
public sealed class ApplicationDbContextTests : IDisposable
{
    readonly TestDb database = new();

    public ApplicationDbContextTests()
    {
        using var db = NewContext();
        db.Database.Migrate();                 // proves the migrations create the schema
        db.Users.Add(new IdentityUser { Id = "owner-1", UserName = "owner", NormalizedUserName = "OWNER" });
        db.SaveChanges();

    }

    public void Dispose() => database.Dispose();

    ApplicationDbContext NewContext() => database.NewDb();

    Guid AddProject(string title = "Lesson 1")
    {
        using var db = NewContext();
        var project = new Project { OwnerId = "owner-1", Title = title, CreatedAtUtc = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc) };
        db.Projects.Add(project);
        db.SaveChanges();
        return project.Id;
    }

    [Test]
    public void A_saved_project_can_be_read_back()
    {
        // Arrange
        var id = AddProject("Lesson 4 - Recursion");

        // Act
        using var db = NewContext();
        var project = db.Projects.Single(p => p.Id == id);

        // Assert
        Assert.That(project.OwnerId, Is.EqualTo("owner-1"));
        Assert.That(project.Title, Is.EqualTo("Lesson 4 - Recursion"));
        Assert.That(project.State, Is.EqualTo(SourceState.Uploading));
        Assert.That(project.Revision, Is.EqualTo(0));
    }

    [Test]
    public void Every_saved_change_raises_the_revision_by_one()
    {
        var id = AddProject();

        using (var db = NewContext())
        {
            db.Projects.Single(p => p.Id == id).State = SourceState.Validating;
            db.SaveChanges();
        }
        using (var db = NewContext())
        {
            db.Projects.Single(p => p.Id == id).State = SourceState.Ready;
            db.SaveChanges();
        }

        using var check = NewContext();
        Assert.That(check.Projects.Single(p => p.Id == id).Revision, Is.EqualTo(2));
    }

    [Test]
    public void An_edit_made_from_an_older_copy_is_refused()
    {
        // Arrange
        var id = AddProject();
        using var first = NewContext();
        using var second = NewContext();
        var mine = first.Projects.Single(p => p.Id == id);
        var theirs = second.Projects.Single(p => p.Id == id);   // both loaded revision 0

        // Act
        mine.Title = "First edit";
        first.SaveChanges();                                     // now revision 1
        theirs.Title = "Stale edit";

        // Assert
        Assert.Throws<DbUpdateConcurrencyException>(() => second.SaveChanges());
        using var check = NewContext();
        Assert.That(check.Projects.Single(p => p.Id == id).Title, Is.EqualTo("First edit"));
    }

    [Test]
    public void The_app_uses_its_own_sql_server_database_for_its_private_storage()
    {
        // Arrange
        using var factory = new TestApp();
        using var scope = factory.Services.CreateScope();

        // Act
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var storage = scope.ServiceProvider.GetRequiredService<PrivateStorage>();

        // Assert
        // ADR-0003: Microsoft SQL Server on the local instance, a database named after the storage root.
        Assert.That(db.Database.IsSqlServer(), Is.True);
        var used = new SqlConnectionStringBuilder(db.Database.GetConnectionString());
        Assert.That(used.InitialCatalog, Is.EqualTo(SqlServerStorage.DatabaseNameFor(storage.Root)));
        // The local SQL Server Express instance, unless this machine names another server (CI does).
        var server = Environment.GetEnvironmentVariable(SqlServerStorage.ServerVariable) is { Length: > 0 } configured
            ? new SqlConnectionStringBuilder(configured).DataSource
            : SqlServerStorage.LocalServer;
        Assert.That(used.DataSource, Is.EqualTo(server));
    }

    [Test]
    public void A_connection_string_points_the_app_at_another_sql_server()
    {
        const string elsewhere = "Server=tcp:example.database.windows.net,1433;Database=cutlist;Encrypt=true";
        using var factory = new TestApp().WithWebHostBuilder(b => b
            .UseSetting("ConnectionStrings:RoughCut", elsewhere));
        using var scope = factory.Services.CreateScope();

        var used = new SqlConnectionStringBuilder(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.GetConnectionString());
        Assert.That((used.DataSource, used.InitialCatalog), Is.EqualTo(("tcp:example.database.windows.net,1433", "cutlist")));
    }

    [Test]
    public void The_migrations_match_the_model()
    {
        // Act
        using var db = NewContext();

        // Assert
        Assert.That(db.Database.GetPendingMigrations(), Is.Empty);
        Assert.That(db.Database.HasPendingModelChanges(), Is.False);
    }

    [Test]
    public void A_project_for_an_account_that_does_not_exist_is_refused()
    {
        using var db = NewContext();
        db.Projects.Add(new Project { OwnerId = "nobody", Title = "Orphan" });

        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Test]
    public void An_account_that_owns_projects_cannot_be_deleted_by_accident()
    {
        AddProject();
        using var db = NewContext();
        db.Users.Remove(db.Users.Single(u => u.Id == "owner-1"));

        // Deleting a project is a deliberate cleanup (F-008), never a side effect of removing an account.
        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

}
