using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RoughCut.Web.Data;

// One writer at a time. The app's check-then-save rules (FRD §4: one active job per input, approval bound to
// one revision, deletion blocking later writes) rely on a write transaction seeing no other write until it
// commits. SQL Server locks rows, not the database, so every transaction the app starts (its own and the ones
// EF opens for SaveChanges) first takes one exclusive application lock that is released when it commits or
// rolls back. Writers queue on that lock in arrival order; reads outside a transaction never wait for it.
public sealed class WriteLock : DbTransactionInterceptor
{
    public const string Resource = "roughcut-writer";
    public const int TimeoutMilliseconds = 15_000;

    public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
    {
        using var command = Command(connection, result);
        Check((int)command.ExecuteScalar()!);
        return result;
    }

    public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData,
        DbTransaction result, CancellationToken cancellationToken = default)
    {
        await using var command = Command(connection, result);
        Check((int)(await command.ExecuteScalarAsync(cancellationToken))!);
        return result;
    }

    static DbCommand Command(DbConnection connection, DbTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "DECLARE @r int; EXEC @r = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', " +
            "@LockOwner = 'Transaction', @LockTimeout = @timeout; SELECT @r;";
        Add(command, "@resource", Resource, DbType.String);
        Add(command, "@timeout", TimeoutMilliseconds, DbType.Int32);
        return command;
    }

    static void Add(DbCommand command, string name, object value, DbType type)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        parameter.DbType = type;
        command.Parameters.Add(parameter);
    }

    // sp_getapplock returns 0 or 1 when granted; -1 timeout, -2 cancelled, -3 deadlock victim, -999 error.
    static void Check(int code)
    {
        if (code < 0) throw new TimeoutException($"The database stayed busy for {TimeoutMilliseconds / 1000} seconds (write lock {code}). Try again.");
    }
}
