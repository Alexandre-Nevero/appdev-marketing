using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace RoughCut.Web.Data;

// The app's Microsoft SQL Server database (FRD §5.1, ADR-0003). By default it lives on the local SQL Server
// Express instance, never under wwwroot, and its name is derived from the private-storage root: two app
// instances that share a root share a database, and each test root gets its own. ConnectionStrings:RoughCut
// points the app at another server instead (Azure SQL in cloud mode, LocalDB, or a full instance).
public static class SqlServerStorage
{
    public const string LocalServer = @".\SQLEXPRESS";

    // Optional: a connection string without a database name for the server that holds the per-root databases,
    // for a machine without the local SQL Server Express instance (for example a CI runner's SQL Server container).
    public const string ServerVariable = "ROUGHCUT_SQLSERVER";

    public static string ConnectionStringFor(string root)
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } configured
            ? configured
            : $"Server={LocalServer};Integrated Security=true;TrustServerCertificate=true";
        return new SqlConnectionStringBuilder(server) { InitialCatalog = DatabaseNameFor(root), ConnectTimeout = 60 }.ConnectionString;
    }

    // Windows paths ignore case ("c:\" and "C:\" are one folder), so the name must too.
    public static string DatabaseNameFor(string root)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (OperatingSystem.IsWindows()) path = path.ToUpperInvariant();
        return "roughcut_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..12];
    }

    // Every connection the app opens goes through here, so the app, the CLI and the tests share one setup:
    // a bounded wait for locked rows, and one writer at a time (WriteLock, enforced by WriteGuard).
    public static DbContextOptionsBuilder Use(DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(connectionString).AddInterceptors(new LockTimeout(), new WriteLock(), new WriteGuard());
}
