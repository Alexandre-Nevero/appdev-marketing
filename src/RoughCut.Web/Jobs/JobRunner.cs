using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Data;
using RoughCut.Web.Models;

namespace RoughCut.Web.Jobs;

// Runs queued jobs one at a time (FRD F-007, §4, Q:jobs, Q:recovery).
// Every run holds a generation number; only a run whose number is still current may publish its result.
public sealed class JobRunner(
    ApplicationDbContext db, IEnumerable<IJobHandler> handlers, IServiceScopeFactory scopes, ActiveRuns active,
    ToolHost host, ILogger<JobRunner> logger)
{
    public const int MaxAttempts = 2;   // Q:recovery: at most one automatic retry

    const string DidNotFinish = "Processing did not finish. No new completed export is available.";   // ERR-009

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(900);       // Q:jobs: per child process
    public TimeSpan CancelCheck { get; set; } = TimeSpan.FromMilliseconds(250);

    // Claims and runs the oldest queued job. Returns false when there was nothing to run.
    public async Task<bool> RunNextAsync(CancellationToken stopping)
    {
        await ReleaseExitedToolsAsync(stopping);   // so other computers waiting on this one's tools go on
        if (active.AnyStuck()) return false;   // a quarantined tool still runs: no second heavy job beside it
        var claim = await ClaimNextAsync(stopping);
        if (claim is null) return false;

        var job = await db.Jobs.AsNoTracking().SingleAsync(j => j.Id == claim.JobId, stopping);
        active.Start(claim.JobId, job.ProjectId);
        try
        {
            return await RunClaimedAsync(claim, job, stopping);
        }
        finally
        {
            active.Finish(claim.JobId);   // only after the tool has exited and staged files are discarded
        }
    }

    async Task<bool> RunClaimedAsync(JobClaim claim, JobRecord job, CancellationToken stopping)
    {
        var log = new CappedLog();
        // Like other .NET services, the last registered handler for a type wins (tests can replace one).
        var handler = handlers.LastOrDefault(h => h.Type == job.Type);
        JobOutcome outcome;
        ToolStuckException? stuckTool = null;

        if (handler is null)
        {
            log.Append($"No handler is installed for {job.Type} jobs.");
            outcome = JobOutcome.Failure(DidNotFinish, retryable: false);
        }
        else
        {
            using var timeLimit = new CancellationTokenSource(Timeout);
            using var cancelRequested = new CancellationTokenSource();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopping, timeLimit.Token, cancelRequested.Token);
            var watcher = WatchForCancelAsync(claim, cancelRequested, stop.Token);
            var tools = new ConcurrentDictionary<int, DateTime>();   // this run's live tools and their start times
            var run = new JobRun(claim.JobId, job.ProjectId, claim.Generation, log, (stage, ms) => ReportAsync(claim, stage, ms))
            {
                Tools = new ToolWatch(
                    (pid, at) => { tools[pid] = at; return RecordToolAsync(claim, pid, at); },
                    pid => tools.TryRemove(pid, out var at) ? ReleaseToolAsync(claim, pid, at) : Task.CompletedTask),
            };
            try
            {
                outcome = await handler.RunAsync(run, stop.Token);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return true;   // the app is shutting down: leave it Running, recovery requeues it on the next start
            }
            catch (OperationCanceledException) when (cancelRequested.IsCancellationRequested)
            {
                outcome = JobOutcome.Failure("Cancelled.", retryable: false);   // FinishAsync records Cancelled
            }
            catch (OperationCanceledException) when (timeLimit.IsCancellationRequested)
            {
                log.Append($"Stopped: the {Timeout.TotalSeconds:0} second time limit was reached.");
                outcome = JobOutcome.Failure(DidNotFinish, retryable: false);
            }
            catch (ToolStuckException stuck)
            {
                // FRD §5.3: its exit could not be verified, so the job is quarantined, not just failed.
                log.Append("The tool did not stop after it was cancelled; the job is held until it exits.");
                logger.LogWarning("Job {JobId} quarantined: its tool did not exit after it was stopped", claim.JobId);
                stuckTool = stuck;
                outcome = JobOutcome.Failure(DidNotFinish, retryable: false);
            }
            catch (Exception error)
            {
                // Only the error type is kept: messages can contain private paths (FRD §5.3).
                log.Append($"The handler failed with {error.GetType().Name}.");
                logger.LogWarning("Job {JobId} handler failed with {ErrorType}", claim.JobId, error.GetType().Name);
                outcome = JobOutcome.Failure(DidNotFinish, retryable: false);
            }
            finally
            {
                await cancelRequested.CancelAsync();
                await watcher;
            }
        }

        if (stuckTool is not null)
        {
            active.Stuck(claim.JobId, job.ProjectId, stuckTool.ProcessId, stuckTool.StartedAtUtc);
            // Recorded for any copy of the app, but never over the record of a newer run's tool: if this run was
            // fenced off meanwhile, this copy still holds its stuck tool in memory (above).
            await db.WriteAsync(() => db.Jobs.Where(j => j.Id == claim.JobId && (j.Generation == claim.Generation || j.StuckProcessId == null))
                .ExecuteUpdateAsync(set => set
                .SetProperty(j => j.StuckProcessHost, host.Name)
                .SetProperty(j => j.StuckProcessId, stuckTool.ProcessId)
                .SetProperty(j => j.StuckProcessStartedAtUtc, stuckTool.StartedAtUtc), CancellationToken.None));
        }
        var published = await FinishAsync(claim.JobId, claim.Generation, outcome, log.ToString(), CancellationToken.None);
        if (!published && outcome.Discard is not null) await outcome.Discard();   // cancelled, fenced or refused
        return true;
    }

    // Hands the oldest queued job to a new run. The concurrency check makes sure only one run can win it.
    public async Task<JobClaim?> ClaimNextAsync(CancellationToken cancellation = default)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            db.ChangeTracker.Clear();
            // A job whose earlier tool may still run (on this computer or another) waits: a new run would replace
            // that tool's record and work beside it.
            var queued = await db.Jobs.Where(j => j.State == JobState.Queued).OrderBy(j => j.CreatedAtUtc).ToListAsync(cancellation);
            var job = queued.FirstOrDefault(j => j.StuckProcessId is not { } pid || !host.IsAlive(j.StuckProcessHost, pid, j.StuckProcessStartedAtUtc));
            if (job is null) return null;

            job.State = JobState.Running;   // saved before any tool starts (F-007)
            job.Generation++;
            job.Attempts++;
            job.StartedAtUtc = DateTime.UtcNow;
            try
            {
                await db.SaveChangesAsync(cancellation);
                return new JobClaim(job.Id, job.Generation);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Cancelled or claimed at the same moment; look again.
            }
        }
        return null;
    }

    // Publishes a run's result, but only if the run still holds the job's current generation.
    // Returns true only when the job succeeded and the result counts.
    public async Task<bool> FinishAsync(Guid jobId, int generation, JobOutcome outcome, string? log,
        CancellationToken cancellation = default)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (await FinishOnceAsync(jobId, generation, outcome, log, cancellation) is { } published) return published;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Cancel arrived at the same moment; read the job again and decide again.
            }
            catch (Exception error) when (error is not OperationCanceledException || !cancellation.IsCancellationRequested)
            {
                // A publish step or the save itself failed part way (a file move, a constraint). Nothing of the run
                // was committed, so the job must still leave Running: never strand it until the next start (BR-006).
                return await FailPublicationAsync(jobId, generation, log, error);
            }
        }
        return false;
    }

    // One attempt. Null means a concurrent change was seen and the caller reads the job again.
    async Task<bool?> FinishOnceAsync(Guid jobId, int generation, JobOutcome outcome, string? log, CancellationToken cancellation)
    {
        db.ChangeTracker.Clear();
        var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == jobId, cancellation);
        if (job is null || job.Generation != generation) return false;   // fenced: a newer run owns it

        // One write transaction: a Publish step's checks (for example "is the approval still current?")
        // and the saved result cannot be split by an edit made in between.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        job.Log = log;
        var published = false;
        if (job.State == JobState.CancelRequested)
        {
            (job.State, job.FinishedAtUtc) = (JobState.Cancelled, DateTime.UtcNow);   // output is discarded
        }
        else if (job.State != JobState.Running)
        {
            return false;
        }
        else if (outcome.Succeeded && !await db.Projects.AnyAsync(
                     p => p.Id == job.ProjectId && p.Lifecycle == ProjectLifecycle.Active, cancellation))
        {
            // F-008: the project started deleting while this run worked; nothing of it may be published.
            (job.State, job.FinishedAtUtc) = (JobState.Cancelled, DateTime.UtcNow);
        }
        else if (outcome.Succeeded)
        {
            // Results and success go into the same save: the job row's concurrency check makes a
            // cancel that arrives at the same moment win, and then nothing of this run is saved.
            try
            {
                if (outcome.Publish is not null) await outcome.Publish(db);
                (job.State, job.FinishedAtUtc) = (JobState.Succeeded, DateTime.UtcNow);
                published = true;
            }
            catch (PublishRefusedException refused)
            {
                // None of the run's results are saved: rows it added and rows it changed (supersede, revoke).
                foreach (var entry in db.ChangeTracker.Entries().Where(e => !ReferenceEquals(e.Entity, job)).ToList())
                    entry.State = EntityState.Detached;
                (job.State, job.Error, job.FinishedAtUtc) = (JobState.Failed, refused.Message, DateTime.UtcNow);
            }
        }
        else
        {
            job.Error = outcome.Error;   // kept even when the job is retried
            if (outcome.Retryable && job.Attempts < MaxAttempts)
                (job.State, job.StartedAtUtc) = (JobState.Queued, null);
            else
                (job.State, job.FinishedAtUtc) = (JobState.Failed, DateTime.UtcNow);
        }

        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return published;
    }

    // The publication transaction is rolled back by now. Only this run's generation is touched, and only while it
    // still has the job; a cancel that was requested meanwhile still ends as Cancelled.
    async Task<bool> FailPublicationAsync(Guid jobId, int generation, string? log, Exception error)
    {
        logger.LogWarning("Job {JobId} could not publish its result: {ErrorType}", jobId, error.GetType().Name);
        db.ChangeTracker.Clear();

        // A commit can fail after it reached the database. A run whose success is saved keeps its result.
        var state = await db.Jobs.AsNoTracking().Where(j => j.Id == jobId && j.Generation == generation)
            .Select(j => (JobState?)j.State).SingleOrDefaultAsync(CancellationToken.None);
        if (state == JobState.Succeeded) return true;

        var now = DateTime.UtcNow;
        await db.WriteAsync(() => db.Jobs
            .Where(j => j.Id == jobId && j.Generation == generation
                        && (j.State == JobState.Running || j.State == JobState.CancelRequested))
            .ExecuteUpdateAsync(set => set
                .SetProperty(j => j.Error, j => j.State == JobState.CancelRequested ? j.Error : DidNotFinish)
                .SetProperty(j => j.State, j => j.State == JobState.CancelRequested ? JobState.Cancelled : JobState.Failed)
                .SetProperty(j => j.FinishedAtUtc, now)
                .SetProperty(j => j.Log, log + $"Publishing the result failed with {error.GetType().Name}.\n")
                .SetProperty(j => j.Revision, j => j.Revision + 1),   // a cancel read before this cannot overwrite it
                CancellationToken.None));
        return false;
    }

    // On start-up, before any new run: jobs left Running by a crash or shutdown are fenced (their old
    // run can never publish), then retried once or failed; jobs waiting to be cancelled become Cancelled.
    // Only safe while this app holds the single-instance lock, so no other run is alive.
    public async Task RecoverAsync(CancellationToken cancellation = default)
    {
        db.ChangeTracker.Clear();

        // Quarantined tools from before the restart: this computer's are held again while that exact process lives,
        // else released. That includes the ordinary tool of a run the crash interrupted: it may outlive the copy that
        // started it. Another computer's tool is left to that computer; it blocks the job and its project meanwhile.
        // A record without a computer (from an older version) or under a name this computer no longer has is never
        // adopted on a matching process ID: the operator is told how to release it once that tool is surely gone.
        await ReleaseExitedToolsAsync(cancellation);
        foreach (var held in await db.Jobs.AsNoTracking().Where(j => j.StuckProcessId != null).ToListAsync(cancellation))
        {
            if (host.IsLocal(held.StuckProcessHost))
                active.Stuck(held.Id, held.ProjectId, held.StuckProcessId!.Value, held.StuckProcessStartedAtUtc);
            else
                logger.LogWarning(
                    "Job {JobId} is held by tool process {ProcessId} recorded on {Host}; this computer is {ThisHost}. Only the " +
                    "computer that started a tool can see it exit and release the job, so it and its project wait. If that " +
                    "computer is gone or was renamed, or the record predates recorded computers, first make sure process " +
                    "{ProcessId} no longer runs on any computer that shares this storage, then set StuckProcessHost, " +
                    "StuckProcessId and StuckProcessStartedAtUtc of job {JobId} in the Jobs table to NULL to release it.",
                    held.Id, held.StuckProcessId, held.StuckProcessHost ?? "an unrecorded computer", host.Name,
                    held.StuckProcessId, held.Id);
        }

        var orphans = await db.Jobs
            .Where(j => j.State == JobState.Running || j.State == JobState.CancelRequested)
            .ToListAsync(cancellation);

        foreach (var job in orphans)
        {
            job.Generation++;
            if (job.State == JobState.CancelRequested)
                (job.State, job.FinishedAtUtc) = (JobState.Cancelled, DateTime.UtcNow);
            else if (job.Attempts < MaxAttempts)
                (job.State, job.StartedAtUtc) = (JobState.Queued, null);
            else
                (job.State, job.Error, job.FinishedAtUtc) = (JobState.Failed, DidNotFinish, DateTime.UtcNow);
        }
        await db.SaveChangesAsync(cancellation);
    }

    // Stops the handler as soon as the job is no longer this run's: cancel was requested or it was fenced.
    async Task WatchForCancelAsync(JobClaim claim, CancellationTokenSource cancelRequested, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(CancelCheck, stop);
                using var scope = scopes.CreateScope();
                var fresh = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var current = await fresh.Jobs.AsNoTracking().Where(j => j.Id == claim.JobId)
                    .Select(j => new { j.State, j.Generation }).SingleAsync(stop);
                if (current.State != JobState.Running || current.Generation != claim.Generation)
                {
                    await cancelRequested.CancelAsync();
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The run ended first.
        }
    }

    // The run's live tool, on its job row. Recorded only for the run that owns the job: a run that lost it gets an
    // error, so ToolProcess stops the tool rather than leave it running with no record naming it.
    async Task RecordToolAsync(JobClaim claim, int processId, DateTime startedAtUtc)
    {
        using var scope = scopes.CreateScope();
        var fresh = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var recorded = await fresh.WriteAsync(() => fresh.Jobs
            .Where(j => j.Id == claim.JobId && j.Generation == claim.Generation)
            .ExecuteUpdateAsync(set => set.SetProperty(j => j.StuckProcessHost, host.Name)
                .SetProperty(j => j.StuckProcessId, processId)
                .SetProperty(j => j.StuckProcessStartedAtUtc, startedAtUtc), CancellationToken.None));
        if (recorded == 0) throw new InvalidOperationException("This run no longer owns its job.");
    }

    // Cleared only for that exact process (same ID and start time), never for another tool recorded since.
    async Task ReleaseToolAsync(JobClaim claim, int processId, DateTime startedAtUtc)
    {
        using var scope = scopes.CreateScope();
        var fresh = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await fresh.WriteAsync(() => fresh.Jobs
            .Where(j => j.Id == claim.JobId && j.StuckProcessHost == host.Name && j.StuckProcessId == processId
                        && j.StuckProcessStartedAtUtc == startedAtUtc)
            .ExecuteUpdateAsync(set => set.SetProperty(j => j.StuckProcessHost, (string?)null)
                .SetProperty(j => j.StuckProcessId, (int?)null)
                .SetProperty(j => j.StuckProcessStartedAtUtc, (DateTime?)null), CancellationToken.None));
    }

    // Clears the records of this computer's tools that have exited, each only if it still names that exact process.
    // Another computer's records, and records without a computer, are never cleared here: a process ID cannot be
    // looked up across computers. A process the app may not inspect counts as alive, so it is never cleared either.
    // Safe without the worker lock (a standby copy calls it too): it starts nothing and touches only those records.
    public async Task ReleaseExitedToolsAsync(CancellationToken cancellation)
    {
        var recorded = await db.Jobs.AsNoTracking().Where(j => j.StuckProcessId != null && j.StuckProcessHost == host.Name)
            .Select(j => new { j.Id, j.StuckProcessId, j.StuckProcessStartedAtUtc }).ToListAsync(cancellation);
        foreach (var tool in recorded.Where(t => !StuckProcess.IsAlive(t.StuckProcessId!.Value, t.StuckProcessStartedAtUtc)))
            await db.WriteAsync(() => db.Jobs.Where(j => j.Id == tool.Id && j.StuckProcessHost == host.Name
                                     && j.StuckProcessId == tool.StuckProcessId && j.StuckProcessStartedAtUtc == tool.StuckProcessStartedAtUtc)
                .ExecuteUpdateAsync(set => set.SetProperty(j => j.StuckProcessHost, (string?)null)
                    .SetProperty(j => j.StuckProcessId, (int?)null)
                    .SetProperty(j => j.StuckProcessStartedAtUtc, (DateTime?)null), cancellation), cancellation);
    }

    // Saves real progress, but only for the run that still owns the job.
    async Task ReportAsync(JobClaim claim, string stage, long? processedMs)
    {
        using var scope = scopes.CreateScope();
        var fresh = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await fresh.WriteAsync(() => fresh.Jobs
            .Where(j => j.Id == claim.JobId && j.Generation == claim.Generation && j.State == JobState.Running)
            .ExecuteUpdateAsync(set => set.SetProperty(j => j.Stage, stage).SetProperty(j => j.ProcessedMs, processedMs)));
    }
}
