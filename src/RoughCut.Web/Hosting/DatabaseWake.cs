using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace RoughCut.Web.Hosting;

// A paused serverless Azure SQL database refuses logins with error 40613 while it resumes, which can take
// over a minute. SqlClient's ConnectRetryCount does not retry that during the first open, so the startup
// migration is retried here instead of crashing. Only resume and throttling errors are retried.
public static class DatabaseWake
{
    static readonly HashSet<int> ResumingErrorNumbers =
    [
        40613, // database not currently available
        40197, // service error while processing the request
        40501, // service is busy
        49918, 49919, 49920, // not enough resources to process the request
        10928, 10929, // resource limit reached
    ];

    public static bool IsResumingErrorNumber(int number) => ResumingErrorNumbers.Contains(number);

    public static bool IsResuming(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is SqlException sql && sql.Errors.Cast<SqlError>().Any(error => IsResumingErrorNumber(error.Number)))
                return true;
        }
        return false;
    }

    public static async Task WaitAsync(
        Func<CancellationToken, Task> connect,
        Func<Exception, bool> isResuming,
        int maxAttempts,
        TimeSpan delay,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await connect(cancellationToken);
                return;
            }
            catch (Exception exception) when (attempt < maxAttempts && isResuming(exception))
            {
                logger.LogWarning(
                    "Database is not available yet, probably resuming (attempt {Attempt} of {MaxAttempts}). Retrying in {DelaySeconds}s.",
                    attempt, maxAttempts, delay.TotalSeconds);
                await Task.Delay(delay, cancellationToken);
            }
        }
    }
}
