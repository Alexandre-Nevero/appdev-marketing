using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using RoughCut.Web.Data;

namespace RoughCut.Web.Tests;

// A real SQL Server database for one test, built by the real migrations on the local SQL Server Express
// instance. Each test gets its own database (named after its own temporary storage root) and drops it
// afterwards, so tests never share rows and never touch the app's own database.
public sealed class TestDb : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("roughcut-db-").FullName;
    public string ConnectionString => SqlServerStorage.ConnectionStringFor(Root);

    public TestDb()
    {
        using var db = NewDb();
        db.Database.Migrate();
    }

    // Options with the app's own interceptors (lock timeout, one writer at a time), plus any test ones.
    public DbContextOptions<ApplicationDbContext> Options(params IInterceptor[] extra) => OptionsFor(ConnectionString, extra);

    public static DbContextOptions<ApplicationDbContext> OptionsFor(string connectionString, params IInterceptor[] extra)
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>();
        SqlServerStorage.Use(builder, connectionString);
        if (extra.Length > 0) builder.AddInterceptors(extra);
        return builder.Options;
    }

    public ApplicationDbContext NewDb(params IInterceptor[] extra) => new(Options(extra));

    public void Dispose()
    {
        Drop(ConnectionString);
        try { Directory.Delete(Root, recursive: true); } catch (IOException) { }
    }

    // Drops a test database: closes this process's pooled connections to it first, then lets EF force
    // single-user and drop it. A database that was never created is fine.
    public static void Drop(string connectionString)
    {
        using (var pooled = new SqlConnection(connectionString)) SqlConnection.ClearPool(pooled);
        try
        {
            using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connectionString).Options);
            db.Database.EnsureDeleted();
        }
        catch (SqlException) { /* already gone */ }
    }
}
