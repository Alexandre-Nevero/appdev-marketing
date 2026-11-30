using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RoughCut.Web.Data;

// The background worker and web requests share one SQLite file. Without a busy timeout, a save that meets
// another save in progress fails at once with "database is locked". This makes every app connection wait
// up to 5 seconds for the lock instead.
public sealed class SqliteBusyTimeout : DbConnectionInterceptor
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
        command.CommandText = $"PRAGMA busy_timeout = {Milliseconds};";
        command.ExecuteNonQuery();
    }
}
