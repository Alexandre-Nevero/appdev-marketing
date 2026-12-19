using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Data;

// State is null when the project is not the owner's (ERR-004, nothing disclosed).
public sealed record DeletionResult(ProjectLifecycle? State, string? Error);

public sealed record UnfinishedDeletion(Guid ProjectId, ProjectLifecycle State, DateTime? RequestedAtUtc);

// F-008 delete and cleanup (US-010, TC-008). In this order:
// 1. one save marks the project Deleting (all access stops), revokes approvals and cancels or stops its jobs;
// 2. wait until no job of the project is still running, in this or any other copy of the app, and no tool of one
//    is still alive;
// 3. remove every managed file: original, work folders, staging and exports;
// 4. purge the private rows, keeping only a tombstone with no title, file name or transcript.
// If 2 or 3 cannot finish, the project stays CleanupFailed (still blocked) and deleting again retries.
public sealed class ProjectDeletion(ApplicationDbContext db, PrivateStorage storage, ActiveRuns runs, ToolHost host)
{
    const string NotYours = "Sign in or open a project you own.";                                // ERR-004
    const string CleanupBlocked = "Access is blocked, but cleanup is not finished. Retry cleanup."; // ERR-010

    public TimeSpan WorkerGrace { get; set; } = TimeSpan.FromSeconds(15);   // longer than the 5 s process-tree kill

    // Test hook: called after access is blocked and jobs are cancelled, before any file is touched.
    public Action? Observe { get; set; }

    public async Task<DeletionResult> DeleteAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var state = await BlockAsync(ownerId, projectId, cancellation);
        if (state is null) return new(null, NotYours);
        if (state == ProjectLifecycle.Deleted) return new(ProjectLifecycle.Deleted, null);   // already done
        Observe?.Invoke();

        if (!await WorkersStoppedAsync(projectId, cancellation) || !await RemoveFilesAsync(projectId, cancellation))
            return await FailedAsync(ownerId, projectId, cancellation);

        await PurgeAsync(ownerId, projectId, cancellation);
        return new(ProjectLifecycle.Deleted, null);
    }

    // Projects whose deletion has started but not finished: shown with a retry control.
    public async Task<IReadOnlyList<UnfinishedDeletion>> UnfinishedAsync(string ownerId, CancellationToken cancellation = default) =>
        await db.Projects.AsNoTracking()
            .Where(p => p.OwnerId == ownerId && (p.Lifecycle == ProjectLifecycle.Deleting || p.Lifecycle == ProjectLifecycle.CleanupFailed))
            .Select(p => new UnfinishedDeletion(p.Id, p.Lifecycle, p.DeletionRequestedAtUtc))
            .ToListAsync(cancellation);

    // Step 1, in one save: access is denied from this moment on.
    async Task<ProjectLifecycle?> BlockAsync(string ownerId, Guid projectId, CancellationToken cancellation)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            db.ChangeTracker.Clear();
            // The write lock (WriteLock) before the reads: no job or approval can be added between reading what to
            // cancel and saving Deleting (writers re-check Active under the same lock, ApplicationDbContext.SaveIfActiveAsync).
            await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
            var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == projectId && p.OwnerId == ownerId, cancellation);
            if (project is null) return null;
            if (project.Lifecycle == ProjectLifecycle.Deleted) return ProjectLifecycle.Deleted;

            if (project.Lifecycle == ProjectLifecycle.Active)
                (project.Lifecycle, project.DeletionRequestedAtUtc) = (ProjectLifecycle.Deleting, DateTime.UtcNow);
            await PlanService.RevokeApprovalsAsync(db, projectId, cancellation);

            // Waiting jobs are cancelled. A running one is asked to stop: its run sees it at the next cancel check
            // (its tool is killed), publishes nothing, and records Cancelled itself. Until then the job says it is
            // still stopping, which every copy of the app can see (step 2 waits for it).
            var now = DateTime.UtcNow;
            await foreach (var job in db.Jobs.Where(j => j.ProjectId == projectId
                               && (j.State == JobState.Queued || j.State == JobState.Running))
                               .AsAsyncEnumerable().WithCancellation(cancellation))
                if (job.State == JobState.Queued) (job.State, job.FinishedAtUtc) = (JobState.Cancelled, now);
                else job.State = JobState.CancelRequested;
            try
            {
                await db.SaveChangesAsync(cancellation);
                await transaction.CommitAsync(cancellation);
                return project.Lifecycle;
            }
            catch (DbUpdateConcurrencyException)
            {
                // A job or the project changed at the same moment; read again and block again.
            }
        }
        return null;
    }

    // Step 2: a fenced run stops at its next cancel check and its tool is killed within 5 seconds. The job may be
    // run by another copy of the app, so the database decides too: no job of the project may still be running or
    // waiting to stop, and no tool recorded for one may still be alive.
    async Task<bool> WorkersStoppedAsync(Guid projectId, CancellationToken cancellation)
    {
        var until = DateTime.UtcNow + WorkerGrace;
        while (runs.ForProject(projectId).Count > 0 || await RecordedAsBusyAsync(projectId, cancellation))
        {
            if (DateTime.UtcNow >= until) return false;   // not proven stopped: never remove files under it
            await Task.Delay(50, cancellation);
        }
        return true;
    }

    async Task<bool> RecordedAsBusyAsync(Guid projectId, CancellationToken cancellation)
    {
        var jobs = await db.Jobs.AsNoTracking()
            .Where(j => j.ProjectId == projectId
                        && (j.State == JobState.Running || j.State == JobState.CancelRequested || j.StuckProcessId != null))
            .Select(j => new { j.State, j.StuckProcessHost, j.StuckProcessId, j.StuckProcessStartedAtUtc })
            .ToListAsync(cancellation);
        // Another computer's tool cannot be looked up here, so it counts as running until that computer releases it.
        return jobs.Any(j => j.State is JobState.Running or JobState.CancelRequested
                             || (j.StuckProcessId is { } pid && host.IsAlive(j.StuckProcessHost, pid, j.StuckProcessStartedAtUtc)));
    }

    // Step 3: every managed path of the project. Folders are named after the job, so leftovers from a crash
    // are found too. Any failure is reported; nothing claims success early.
    async Task<bool> RemoveFilesAsync(Guid projectId, CancellationToken cancellation)
    {
        var sourcePaths = await db.Sources.AsNoTracking().Where(s => s.ProjectId == projectId)
            .Select(s => new { s.StoredPath, s.OriginalPath }).SingleOrDefaultAsync(cancellation);
        var jobs = await db.Jobs.AsNoTracking().Where(j => j.ProjectId == projectId).Select(j => j.Id).ToListAsync(cancellation);
        var exports = await db.Exports.AsNoTracking().Where(e => e.ProjectId == projectId).Select(e => e.Folder).ToListAsync(cancellation);

        var folders = jobs.SelectMany(id => new[]
        {
            Path.Combine(storage.Root, "jobs", id.ToString("N")),
            Path.Combine(storage.Root, "exports", ".staging", id.ToString("N")),
            Path.Combine(storage.Root, "exports", id.ToString("N")),
        }).Concat(exports).Distinct();

        var removed = true;
        foreach (var file in new[] { sourcePaths?.StoredPath, sourcePaths?.OriginalPath }
                     .Where(p => p is not null).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (File.Exists(file)) File.Delete(file!);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                removed = false;
            }
        }
        try
        {
            // The original's own generated folder, sources/<project>, goes with it.
            var folder = Path.Combine(storage.Root, "sources", projectId.ToString("N"));
            if (removed && Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            removed = false;
        }
        foreach (var folder in folders)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                removed = false;
            }
        }
        return removed;
    }

    async Task<DeletionResult> FailedAsync(string ownerId, Guid projectId, CancellationToken cancellation)
    {
        db.ChangeTracker.Clear();
        await db.WriteAsync(() => db.Projects.Where(p => p.Id == projectId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.Lifecycle, ProjectLifecycle.CleanupFailed), cancellation), cancellation);
        db.Events.Add(new AppEvent { Kind = EventKind.CleanupFailed, OwnerId = ownerId, ProjectId = projectId });
        await db.SaveChangesAsync(cancellation);
        return new(ProjectLifecycle.CleanupFailed, CleanupBlocked);
    }

    // Step 4: private payload is deleted, not hidden. The tombstone keeps only ID, owner, state and times.
    async Task PurgeAsync(string ownerId, Guid projectId, CancellationToken cancellation)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        await db.Exports.Where(e => e.ProjectId == projectId).ExecuteDeleteAsync(cancellation);
        await db.Approvals.Where(a => a.ProjectId == projectId).ExecuteDeleteAsync(cancellation);
        await db.PlanRevisions.Where(r => r.ProjectId == projectId).ExecuteDeleteAsync(cancellation);   // cuts, decisions cascade
        await db.AnalysisRuns.Where(r => r.ProjectId == projectId).ExecuteDeleteAsync(cancellation);    // candidates cascade
        await db.Candidates.Where(c => c.ProjectId == projectId).ExecuteDeleteAsync(cancellation);
        await db.Sections.Where(s => s.ProjectId == projectId).ExecuteDeleteAsync(cancellation);        // takes cascade
        await db.TranscriptRevisions.Where(r => r.ProjectId == projectId).ExecuteDeleteAsync(cancellation); // lines cascade
        await db.Jobs.Where(j => j.ProjectId == projectId).ExecuteDeleteAsync(cancellation);              // logs may hold paths
        await db.Sources.Where(s => s.ProjectId == projectId).ExecuteDeleteAsync(cancellation);
        await db.Projects.Where(p => p.Id == projectId).ExecuteUpdateAsync(set => set
            .SetProperty(p => p.Title, "Deleted project")
            .SetProperty(p => p.Lifecycle, ProjectLifecycle.Deleted)
            .SetProperty(p => p.DeletedAtUtc, DateTime.UtcNow), cancellation);
        db.Events.Add(new AppEvent { Kind = EventKind.CleanupCompleted, OwnerId = ownerId, ProjectId = projectId });
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
    }
}
