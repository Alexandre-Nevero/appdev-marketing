using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;

namespace RoughCut.Web.Data;

// Removed = leftover folders and files deleted; DeletionsFinished = unfinished project deletions completed.
public sealed record CleanupReport(int Removed, int DeletionsFinished);

// Runs each time the worker takes the lead, after job recovery and before any job runs (F-007, F-008): a crash
// can leave private files that no record owns. Only the app's own generated folders are touched, and only
// names it generated (job, project and file IDs); anything else in storage is left alone. The app may already be
// serving imports while this runs: an import moves its original into place and saves its project under one write
// transaction, and step 4 holds the same lock, so it never takes an original that is being saved for a leftover.
public sealed class StartupCleanup(ApplicationDbContext db, PrivateStorage storage, ProjectDeletion deletion, ActiveRuns active, ToolHost host)
{
    // An import still uploading writes to staging; only files untouched this long are leftovers.
    public static readonly TimeSpan StagingAge = TimeSpan.FromHours(1);

    public async Task<CleanupReport> RunAsync(CancellationToken cancellation = default)
    {
        // 1. Deletions a crash or a locked file interrupted. Nothing runs yet, so each can finish now.
        var unfinished = await db.Projects.AsNoTracking()
            .Where(p => p.Lifecycle == ProjectLifecycle.Deleting || p.Lifecycle == ProjectLifecycle.CleanupFailed)
            .Select(p => new { p.Id, p.OwnerId }).ToListAsync(cancellation);
        var finished = 0;
        foreach (var project in unfinished)
            if ((await deletion.DeleteAsync(project.OwnerId, project.Id, cancellation)).State == ProjectLifecycle.Deleted)
                finished++;

        var removed = 0;

        // 2. Work and staging folders of jobs: no job runs yet, so each is a leftover, unless its job is
        //    quarantined and its stuck tool may still be writing there, on this computer or on another one.
        var recorded = (await db.Jobs.AsNoTracking().Where(j => j.StuckProcessId != null)
                .Select(j => new { j.Id, j.StuckProcessHost, j.StuckProcessId, j.StuckProcessStartedAtUtc }).ToListAsync(cancellation))
            .Where(j => host.IsAlive(j.StuckProcessHost, j.StuckProcessId!.Value, j.StuckProcessStartedAtUtc))
            .Select(j => j.Id).ToHashSet();
        bool Busy(string folder) => active.Busy(IdOf(folder)) || recorded.Contains(IdOf(folder));
        removed += RemoveFolders(Path.Combine(storage.Root, "jobs"), folder => !Busy(folder));
        removed += RemoveFolders(Path.Combine(storage.Root, "exports", ".staging"), folder => !Busy(folder));

        // 3. Export folders no published export points to (a crash between moving the folder and saving).
        var published = (await db.Exports.AsNoTracking().Select(e => e.Folder).ToListAsync(cancellation))
            .Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        removed += RemoveFolders(Path.Combine(storage.Root, "exports"), folder => !published.Contains(Normalize(folder)));

        // 4. Source folders no source points to (a crash between moving the upload and saving the project).
        //    Both StoredPath (working copy) and OriginalPath count as owned, so a Preparing project whose
        //    StoredPath is still null is never treated as an orphan.
        //    Under the database write lock (one writer at a time, WriteLock): an import moving its original waits for it.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var paths = await db.Sources.AsNoTracking()
            .Where(s => s.StoredPath != null || s.OriginalPath != null)
            .Select(s => new { s.StoredPath, s.OriginalPath })
            .ToListAsync(cancellation);
        var originals = paths
            .SelectMany(s => new[] { s.StoredPath, s.OriginalPath })
            .Where(path => path is not null)
            .Select(path => Normalize(Path.GetDirectoryName(path!)!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        removed += RemoveFolders(Path.Combine(storage.Root, "sources"), folder => !originals.Contains(Normalize(folder)));
        await transaction.CommitAsync(cancellation);

        // 5. Upload staging files old enough that no import can still be writing them.
        if (Directory.Exists(storage.Staging))
            foreach (var file in Directory.GetFiles(storage.Staging))
                if (Guid.TryParseExact(Path.GetFileName(file), "N", out _)
                    && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > StagingAge && TryDelete(() => File.Delete(file)))
                    removed++;

        return new(removed, finished);
    }

    // Removes the subfolders of `parent` that carry a generated ID name and that `leftover` says nobody owns.
    static int RemoveFolders(string parent, Func<string, bool> leftover)
    {
        if (!Directory.Exists(parent)) return 0;
        var removed = 0;
        foreach (var folder in Directory.GetDirectories(parent))
            if (Guid.TryParseExact(Path.GetFileName(folder), "N", out _) && leftover(folder)
                && TryDelete(() => Directory.Delete(folder, recursive: true)))
                removed++;
        return removed;
    }

    // A file still held open is left for the next start; it is private and never served.
    static bool TryDelete(Action delete)
    {
        try
        {
            delete();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static Guid IdOf(string folder) => Guid.ParseExact(Path.GetFileName(folder), "N");   // only called on ID names

    static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
