using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RoughCut.Web.Data;

// Keeps "one writer at a time" true as the code grows. The write lock (WriteLock) is taken when a transaction
// starts, so a write sent without one would skip it. Saves always get a transaction (ApplicationDbContext), and bulk
// ExecuteUpdate/ExecuteDelete calls go through ApplicationDbContext.WriteAsync; this refuses any other write loudly instead
// of letting it race a deletion or an approval. EF Core's own migration bookkeeping is left alone.
public sealed partial class WriteGuard : DbCommandInterceptor
{
    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Check(command);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Check(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Check(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Check(command);
        return ValueTask.FromResult(result);
    }

    static void Check(DbCommand command)
    {
        if (command.Transaction is not null || !Write().IsMatch(command.CommandText) || command.CommandText.Contains("__EFMigrations"))
            return;
        throw new InvalidOperationException(
            "A database write ran outside a transaction, so it skipped the app's write lock. Use SaveChanges or ApplicationDbContext.WriteAsync.");
    }

    // The first statement after any SET options is an INSERT, UPDATE, DELETE or MERGE.
    [GeneratedRegex(@"^\s*(?:SET\s+[A-Z_]+\s+(?:ON|OFF)\s*;\s*)*(?:INSERT|UPDATE|DELETE|MERGE)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Write();
}
