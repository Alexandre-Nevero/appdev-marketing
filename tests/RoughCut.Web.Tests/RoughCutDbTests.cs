using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// Real SQLite (in memory), built by the real migrations: FRD §5.1, §6.3 and §4.
public sealed class RoughCutDbTests : IDisposable
{
    readonly SqliteConnection connection = new("Data Source=:memory:");

    public RoughCutDbTests()
    {
        connection.Open();                     // the in-memory database lives as long as this connection
        using var db = NewContext();
        db.Database.Migrate();                 // proves the migrations create the schema
        db.Users.Add(new IdentityUser { Id = "owner-1", UserName = "owner", NormalizedUserName = "OWNER" });
        db.SaveChanges();

    }

    public void Dispose() => connection.Dispose();

    RoughCutDb NewContext() => new(new DbContextOptionsBuilder<RoughCutDb>().UseSqlite(connection).Options);

    Guid AddProject(string title = "Lesson 1")
    {
        using var db = NewContext();
        var project = new Project { OwnerId = "owner-1", Title = title, CreatedAtUtc = new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc) };
        db.Projects.Add(project);
        db.SaveChanges();
        return project.Id;
    }

    [Fact]
    public void A_saved_project_can_be_read_back()
    {
        var id = AddProject("Lesson 4 - Recursion");

        using var db = NewContext();
        var project = db.Projects.Single(p => p.Id == id);

        Assert.Equal("owner-1", project.OwnerId);
        Assert.Equal("Lesson 4 - Recursion", project.Title);
        Assert.Equal(SourceState.Uploading, project.State);
        Assert.Equal(0, project.Revision);
    }

    [Fact]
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
        Assert.Equal(2, check.Projects.Single(p => p.Id == id).Revision);
    }

    [Fact]
    public void An_edit_made_from_an_older_copy_is_refused()
    {
        var id = AddProject();
        using var first = NewContext();
        using var second = NewContext();
        var mine = first.Projects.Single(p => p.Id == id);
        var theirs = second.Projects.Single(p => p.Id == id);   // both loaded revision 0

        mine.Title = "First edit";
        first.SaveChanges();                                     // now revision 1
        theirs.Title = "Stale edit";

        Assert.Throws<DbUpdateConcurrencyException>(() => second.SaveChanges());
        using var check = NewContext();
        Assert.Equal("First edit", check.Projects.Single(p => p.Id == id).Title);
    }

    [Fact]
    public void The_app_keeps_its_database_in_private_storage()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Test"));
        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<RoughCutDb>();
        var storage = scope.ServiceProvider.GetRequiredService<PrivateStorage>();

        Assert.Equal($"Data Source={Path.Combine(storage.Root, "roughcut.db")}", db.Database.GetConnectionString());
    }

    [Fact]
    public void A_project_for_an_account_that_does_not_exist_is_refused()
    {
        using var db = NewContext();
        db.Projects.Add(new Project { OwnerId = "nobody", Title = "Orphan" });

        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public void An_account_that_owns_projects_cannot_be_deleted_by_accident()
    {
        AddProject();
        using var db = NewContext();
        db.Users.Remove(db.Users.Single(u => u.Id == "owner-1"));

        // Deleting a project is a deliberate cleanup (F-008), never a side effect of removing an account.
        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

}
