using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;

namespace RoughCut.Web.Tests;

// The background worker and web requests write to the same SQLite file. A save that meets another
// save in progress must wait briefly, not fail with "database is locked" (lost lockout counts, failed cancels).
public sealed class DatabaseConcurrencyTests
{
    [Fact]
    public async Task A_save_waits_for_another_writer_instead_of_failing()
    {
        using var app = new TestApp();
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        string file = "";
        app.WithDb(db => file = db.Database.GetDbConnection().DataSource);

        // Someone else holds the write lock for half a second.
        await using var other = new SqliteConnection($"Data Source={file}");
        await other.OpenAsync();
        await using (var begin = other.CreateCommand())
        {
            begin.CommandText = "BEGIN IMMEDIATE";
            await begin.ExecuteNonQueryAsync();
        }
        var release = Task.Run(async () =>
        {
            await Task.Delay(500);
            await using var commit = other.CreateCommand();
            commit.CommandText = "COMMIT";
            await commit.ExecuteNonQueryAsync();
        });

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RoughCutDb>();
        // Two rows: EF Core then uses a transaction, like a real import or cancel does.
        db.Events.Add(new AppEvent { Kind = EventKind.ImportValidated });
        db.Events.Add(new AppEvent { Kind = EventKind.ImportRejected });
        await db.SaveChangesAsync();   // must wait for the lock, then succeed

        await release;
        Assert.Equal(2, await db.Events.CountAsync());
    }

    [Fact]
    public async Task Every_app_connection_waits_up_to_five_seconds_for_a_lock()
    {
        using var app = new TestApp();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RoughCutDb>();

        await db.Database.OpenConnectionAsync();
        await using var pragma = db.Database.GetDbConnection().CreateCommand();
        pragma.CommandText = "PRAGMA busy_timeout";

        Assert.Equal(5_000L, (long)(await pragma.ExecuteScalarAsync())!);
    }
}
