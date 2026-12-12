using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RoughCut.Web.Data;

// Web requests and the background worker share one SQL Server database. This makes every app connection wait
// up to 5 seconds for a locked row instead of failing at once with a lock-timeout error.
public sealed class LockTimeout : DbConnectionInterceptor
{
    public const int Milliseconds = 5_000;

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Apply(connection);

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Apply(connection);
        return Task.CompletedTask;
    }

    static void Apply(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SET LOCK_TIMEOUT {Milliseconds};";
        command.ExecuteNonQuery();
    }
}
