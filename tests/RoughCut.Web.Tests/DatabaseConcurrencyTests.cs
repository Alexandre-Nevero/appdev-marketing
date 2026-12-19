using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// The background worker and web requests write to the same SQL Server database, one writer at a time
// (WriteLock). A save that meets another write in progress must wait briefly, not fail (lost lockout counts,
// failed cancels).
public sealed class DatabaseConcurrencyTests
{
    // Someone else holds the app's write lock for half a second; the returned task lets it go.
    static async Task<Task> HoldWriteLockAsync(string connectionString)
    {
        var other = new SqlConnection(connectionString);
        await other.OpenAsync();
        var holding = (SqlTransaction)await other.BeginTransactionAsync();
        await using (var take = new SqlCommand(
            $"DECLARE @r int; EXEC @r = sp_getapplock @Resource = '{WriteLock.Resource}', @LockMode = 'Exclusive', @LockOwner = 'Transaction'; SELECT @r", other, holding))
            Assert.That((int)(await take.ExecuteScalarAsync())!, Is.GreaterThanOrEqualTo(0), "The test could not take the write lock.");
        return Task.Run(async () =>
        {
            await Task.Delay(500);
            await holding.CommitAsync();
            await other.DisposeAsync();
        });
    }

    static async Task<long> TimedAsync(Func<Task> write)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        await write();
        return waited.ElapsedMilliseconds;
    }

    [Test]
    public async Task A_save_waits_for_another_writer_instead_of_failing()
    {
        using var app = new TestApp();
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        var release = await HoldWriteLockAsync(SqlServerStorage.ConnectionStringFor(app.Root));

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Events.Add(new AppEvent { Kind = EventKind.ImportValidated });
        db.Events.Add(new AppEvent { Kind = EventKind.ImportRejected });
        var waited = await TimedAsync(() => db.SaveChangesAsync());   // must wait for the lock, then succeed

        await release;
        Assert.That(waited, Is.GreaterThanOrEqualTo(400), $"The save did not wait for the other writer ({waited} ms).");
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(2));
    }

    // EF Core sends a one-row save without a transaction of its own; it must still queue behind other writers.
    [Test]
    public async Task A_one_row_save_also_waits_for_another_writer()
    {
        using var app = new TestApp();
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        var release = await HoldWriteLockAsync(SqlServerStorage.ConnectionStringFor(app.Root));

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Events.Add(new AppEvent { Kind = EventKind.ImportValidated });
        var waited = await TimedAsync(() => db.SaveChangesAsync());

        await release;
        Assert.That(waited, Is.GreaterThanOrEqualTo(400), $"A one-row save did not wait for the other writer ({waited} ms).");
    }

    // The worker's bulk updates (here: clearing an exited tool's record) must queue behind other writers too, or one
    // could land between a deletion's read and its delete.
    [Test]
    public async Task A_bulk_update_from_the_worker_waits_for_another_writer()
    {
        const int gone = 2_000_000_001;   // a process ID no computer here is running
        using var bed = new JobTestBed(new TestHandler());
        var job = (await bed.Submit()).Job!;
        bed.WithDb(db =>
        {
            var row = db.Jobs.Single(j => j.Id == job.Id);
            (row.State, row.StuckProcessHost, row.StuckProcessId, row.StuckProcessStartedAtUtc) =
                (JobState.Failed, Environment.MachineName, gone, DateTime.UtcNow.AddMinutes(-5));
            db.SaveChanges();
        });
        var release = await HoldWriteLockAsync(bed.ConnectionString);

        var waited = await TimedAsync(() => bed.UseAsync(async s =>
        {
            await s.GetRequiredService<RoughCut.Web.Jobs.JobRunner>().ReleaseExitedToolsAsync(CancellationToken.None);
            return 0;
        }));

        await release;
        Assert.That(waited, Is.GreaterThanOrEqualTo(400), $"The worker's bulk update did not wait for the other writer ({waited} ms).");
        Assert.That(bed.Load(job.Id).StuckProcessId, Is.Null);
    }

    [Test]
    public async Task A_bulk_update_outside_a_transaction_is_refused_rather_than_skipping_the_lock()
    {
        // Arrange
        using var bed = new JobTestBed(new TestHandler());
        var job = (await bed.Submit()).Job!;

        // Act
        var refused = Assert.ThrowsAsync<InvalidOperationException>(() => bed.UseAsync(s =>
            s.GetRequiredService<ApplicationDbContext>().Jobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(set => set.SetProperty(j => j.Stage, "x"))));

        // Assert
        Assert.That(refused!.Message, Does.Contain("outside a transaction"));
        Assert.That(bed.Load(job.Id).Stage, Is.Not.EqualTo("x"));
    }

    [Test]
    public async Task Every_app_connection_waits_up_to_five_seconds_for_a_locked_row()
    {
        // Arrange
        using var app = new TestApp();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();

        // Act
        await db.Database.OpenConnectionAsync();
        await using var setting = db.Database.GetDbConnection().CreateCommand();
        setting.CommandText = "SELECT @@LOCK_TIMEOUT";

        // Assert
        Assert.That((int)(await setting.ExecuteScalarAsync())!, Is.EqualTo(LockTimeout.Milliseconds));
    }
}
