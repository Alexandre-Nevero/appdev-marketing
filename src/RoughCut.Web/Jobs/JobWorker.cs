using RoughCut.Web.Media;

namespace RoughCut.Web.Jobs;

// The app's one background worker (FRD §5.1): recovers interrupted jobs and cleans up once, then runs queued jobs
// one at a time. It never stops the app: a failed pass (for example before the database exists) is logged
// and tried again.
public sealed class JobWorker(IServiceScopeFactory scopes, PrivateStorage storage, ILogger<JobWorker> logger)
    : BackgroundService
{
    static readonly TimeSpan Idle = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var instance = InstanceLock.TryAcquire(storage.Root);
        if (instance is null)
        {
            logger.LogWarning("Another copy of the app is running jobs, so this copy will not.");
            return;
        }

        var recovered = false;
        while (!stopping.IsCancellationRequested)
        {
            var ran = false;
            try
            {
                using var scope = scopes.CreateScope();
                var runner = scope.ServiceProvider.GetRequiredService<JobRunner>();
                if (!recovered)
                {
                    await runner.RecoverAsync(stopping);
                    // After recovery and before any run: retry unfinished deletions, remove crash leftovers.
                    var report = await scope.ServiceProvider.GetRequiredService<RoughCut.Web.Data.StartupCleanup>().RunAsync(stopping);
                    if (report.Removed > 0 || report.DeletionsFinished > 0)
                        logger.LogInformation("Start-up cleanup removed {Removed} leftover items and finished {Deletions} deletions.",
                            report.Removed, report.DeletionsFinished);
                    recovered = true;
                }
                ran = await runner.RunNextAsync(stopping);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                break;
            }
            catch (Exception error)
            {
                logger.LogWarning("A job worker pass failed with {ErrorType}; trying again.", error.GetType().Name);
            }

            if (!ran)
            {
                try { await Task.Delay(Idle, stopping); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
}
