using RoughCut.Web.Media;

namespace RoughCut.Web.Jobs;

// The app's one background worker (FRD §5.1): recovers interrupted jobs and cleans up, then runs queued jobs
// one at a time. It never stops the app: a failed pass (for example before the database exists) is logged
// and tried again. A copy that starts while another copy holds the worker lock waits on standby and takes over
// when that copy stops, so jobs never wait for a restart of this copy. On standby it runs no job, recovery or
// cleanup, but it keeps releasing the records of its own computer's exited tools: no other computer can see them
// exit, and the copy running jobs waits on them.
public sealed class JobWorker(IServiceScopeFactory scopes, PrivateStorage storage,
    RoughCut.Web.Hosting.DatabaseReadiness database, ILogger<JobWorker> logger, IConfiguration configuration)
    : BackgroundService
{
    readonly bool autoAnalyze = configuration.GetValue("Jobs:AutoAnalyze", true);

    static readonly TimeSpan Idle = TimeSpan.FromSeconds(1);
    static readonly TimeSpan Standby = TimeSpan.FromSeconds(2);   // how often a standby copy tries for the lock

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        // Jobs need the database, so the worker wakes and prepares it (Storage:AutoMigrate) and waits for that.
        try { await database.EnsureReadyAsync(stopping); }
        catch (OperationCanceledException) { return; }

        var waiting = false;
        while (!stopping.IsCancellationRequested)
        {
            using (var instance = InstanceLock.TryAcquire(storage.Root))
            {
                if (instance is not null)
                {
                    if (waiting) logger.LogInformation("The other copy of the app stopped; this copy now runs jobs.");
                    await LeadAsync(stopping);   // holds the lock until the app stops
                    return;
                }
            }
            if (!waiting) logger.LogWarning("Another copy of the app is running jobs, so this copy waits.");
            waiting = true;
            await ReleaseOwnToolsAsync(stopping);
            try { await Task.Delay(Standby, stopping); }
            catch (OperationCanceledException) { return; }
        }
    }

    bool releaseFailed;

    // Standby only: clears this computer's exited tools (compare-and-clear, see JobRunner.ReleaseExitedToolsAsync).
    // A failure (for example before the database exists) is logged once and tried again on the next tick.
    async Task ReleaseOwnToolsAsync(CancellationToken stopping)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<JobRunner>().ReleaseExitedToolsAsync(stopping);
            releaseFailed = false;
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            if (!releaseFailed)
                logger.LogWarning("Releasing this computer's exited tools on standby failed with {ErrorType}; trying again.",
                    error.GetType().Name);
            releaseFailed = true;
        }
    }

    // Only called while this copy holds the lock: recovery and cleanup assume no other copy runs jobs.
    async Task LeadAsync(CancellationToken stopping)
    {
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
                // Between jobs: start the first pass of any newly prepared recording (Jobs:AutoAnalyze, on by default).
                if (!ran && autoAnalyze)
                    ran = await scope.ServiceProvider.GetRequiredService<AutoPipeline>().AdvanceAllAsync(stopping) > 0;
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
