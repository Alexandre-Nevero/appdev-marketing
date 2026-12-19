using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using System.Security.Cryptography;
using RoughCut.Web.Models;


namespace RoughCut.Web.Media;

// One problem with the import form. Field is "Title", "Consent", "Recording", or "" for the whole form.
public sealed record ImportError(string Field, string Message);

// ProjectId is set when a project was created (Ready or Rejected); Errors when the form was refused.
public sealed record ImportResult(Guid? ProjectId, IReadOnlyList<ImportError> Errors);

// F-001: stream the upload into private staging, hash it, probe it, check it against the tested list, then
// keep it (Ready on fast path, or Preparing with a queued Normalize job) or discard it (Rejected).
public sealed class ImportService(ApplicationDbContext db, PrivateStorage storage, MediaProbe probe, DiskSpace? disk = null, JobQueue? queue = null)
{
    public long MaxBytes { get; private init; } = 1_073_741_824;   // FRD Q:input: 1 GiB

    // Tests use a small cap instead of writing a gigabyte to disk.
    public ImportService WithMaxBytes(long maxBytes) => new(db, storage, probe, disk, queue) { MaxBytes = maxBytes };

    public async Task<ImportResult> ImportAsync(string ownerId, string? title, bool consent, string fileName,
        Stream upload, CancellationToken cancellation = default)
    {
        // ERR-001: check the form before touching the file.
        var errors = CheckForm(title, consent);
        if (errors.Count > 0) return Refused(errors);

        // ERR-003 before writing anything: room for the whole upload (its size, or the 1 GiB cap if unknown).
        var expected = upload.CanSeek ? upload.Length - upload.Position : MaxBytes;
        if (disk is not null && !disk.HasRoomFor(storage.Root, expected)) return Refused([StorageUnavailable]);

        string staging;
        try
        {
            staging = storage.NewStagingFile();
        }
        catch (IOException)
        {
            return Refused([StorageUnavailable]);
        }

        var started = System.Diagnostics.Stopwatch.StartNew();
        string? storedFolder = null;   // the moved original's folder until the project that owns it is saved
        Guid? committing = null;       // the project whose commit was attempted: if it throws, it may still have committed
        try
        {
            var copied = await CopyAndHashAsync(upload, staging, cancellation);
            if (copied is null)
                return Refused([new("Recording", "This recording is outside the supported format. It is larger than 1 GiB.")]);
            var (bytes, sha256) = copied.Value;

            var report = await probe.ProbeAsync(staging, cancellation);
            var check = report is null
                ? new ImportCheck(ImportDecision.Rejected, null, null,
                    "This recording is outside the supported format. It could not be read as a video file.", [])
                : MediaFormat.CheckImport(report);

            if (check.Decision == ImportDecision.NeedsNormalize && disk is not null
                && !disk.HasRoomFor(storage.Root, NormalizeHandler.WorkingCopyEstimateBytes(check.Original!.DurationMs)))
                return Refused([StorageUnavailable]);

            var state = check.Decision switch
            {
                ImportDecision.FastPath => SourceState.Ready,
                ImportDecision.NeedsNormalize => SourceState.Preparing,
                _ => SourceState.Rejected,
            };
            var project = new Project
            {
                OwnerId = ownerId,
                Title = title!.Trim(),
                ConsentedAtUtc = DateTime.UtcNow,
                CreatedAtUtc = DateTime.UtcNow,
                State = state,
            };
            var source = new Source
            {
                ProjectId = project.Id,
                DisplayName = Path.GetFileName(fileName.Replace('\\', '/')),
                Sha256 = sha256,
                OriginalSha256 = check.Accepted ? sha256 : null,
                Bytes = bytes,
                Rejection = check.Rejection,
                Notes = [.. check.Notes],
            };

            // The move and the save happen under one write transaction (one writer at a time, WriteLock): start-up cleanup
            // holds the same lock while it looks for originals no project owns, so it never sees this one half done.
            await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
            if (check.Decision == ImportDecision.FastPath && check.Facts is { } facts)
            {
                source.DurationMs = (long)facts.Duration.TotalMilliseconds;
                (source.VideoCodec, source.AudioCodec) = (facts.VideoCodec, facts.AudioCodec);
                (source.Width, source.Height, source.FramesPerSecond) = (facts.Width, facts.Height, facts.FramesPerSecond);

                // Keep the original byte for byte, under a generated name, never the uploaded one.
                var folder = Path.Combine(storage.Root, "sources", project.Id.ToString("N"));
                Directory.CreateDirectory(folder);
                storedFolder = folder;
                var originalPath = Path.Combine(folder, "original.mp4");
                File.Move(staging, originalPath);
                source.StoredPath = originalPath;
                source.OriginalPath = originalPath;
            }
            else if (check.Decision == ImportDecision.NeedsNormalize && check.Original is { } original)
            {
                source.DurationMs = original.DurationMs;
                source.OriginalSummary = original.Summary;

                var folder = Path.Combine(storage.Root, "sources", project.Id.ToString("N"));
                Directory.CreateDirectory(folder);
                storedFolder = folder;
                var extension = original.IsQuickTime ? ".mov" : ".mp4";
                var originalPath = Path.Combine(folder, "original" + extension);
                File.Move(staging, originalPath);
                source.OriginalPath = originalPath;
            }

            db.Projects.Add(project);
            db.Sources.Add(source);
            if (check.Decision != ImportDecision.NeedsNormalize)
            {
                // PRD §6.5: saved together with the project, so the event and the project never disagree.
                // Preparing projects record ImportValidated once Normalize passes MediaFormat.Check (BR-006).
                db.Events.Add(new AppEvent
                {
                    Kind = check.Decision == ImportDecision.FastPath ? EventKind.ImportValidated : EventKind.ImportRejected,
                    OwnerId = ownerId,
                    ProjectId = project.Id,
                    DurationMs = started.ElapsedMilliseconds,
                });
            }
            await db.SaveChangesAsync(cancellation);

            if (check.Decision == ImportDecision.NeedsNormalize)
            {
                var jobs = queue ?? new JobQueue(db);
                var queued = await jobs.SubmitAsync(ownerId, project.Id, JobType.Normalize,
                    NormalizeHandler.RequestKey(sha256), cancellation);
                if (queued.Error is not null)
                {
                    await transaction.RollbackAsync(cancellation);
                    return Refused([new("", queued.Error)]);
                }
            }

            committing = project.Id;
            await transaction.CommitAsync(cancellation);
            storedFolder = null;   // owned by the saved project from here on
            return new ImportResult(project.Id, []);
        }
        catch (ToolUnavailableException)
        {
            return Refused([new("", "A local processing dependency is unavailable. Check setup.")]);   // ERR-006
        }
        catch (IOException)
        {
            return Refused([StorageUnavailable]);
        }
        finally
        {
            if (File.Exists(staging)) File.Delete(staging);   // rejected, refused, failed or interrupted
            // A commit that threw may have taken effect: the saved project then owns the original. Only one known not
            // to be saved is removed; when that cannot be told it stays for start-up cleanup, which removes it if
            // no project owns it.
            if (storedFolder is not null && committing is { } attempted && await SavedAsync(attempted) is not false)
                storedFolder = null;
            // Moved into place but never saved: no record will ever own it, so it goes now (F-001, F-008).
            if (storedFolder is not null)
                try { Directory.Delete(storedFolder, recursive: true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // start-up cleanup retries
        }
    }

    // Whether the project was saved, asked through a fresh context (this one's transaction has failed) and without
    // the request's cancellation. Null when the database cannot say.
    async Task<bool?> SavedAsync(Guid projectId)
    {
        try
        {
            await using var fresh = new ApplicationDbContext((DbContextOptions<ApplicationDbContext>)db.GetService<IDbContextOptions>());
            return await fresh.Projects.AsNoTracking().AnyAsync(p => p.Id == projectId, CancellationToken.None);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Re-queues a failed or cancelled Normalize job for a Preparing project. Returns an error message or null.
    public async Task<string?> RetryNormalizeAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var row = await (
            from p in db.Projects.AsNoTracking()
            where p.Id == projectId && p.OwnerId == ownerId && p.State == SourceState.Preparing
                  && p.Lifecycle == ProjectLifecycle.Active
            join s in db.Sources.AsNoTracking() on p.Id equals s.ProjectId
            select new { s.OriginalPath, s.OriginalSha256, s.DurationMs }
        ).SingleOrDefaultAsync(cancellation);
        if (row is null || row.OriginalPath is null || row.OriginalSha256 is null || !File.Exists(row.OriginalPath))
            return "Sign in or open a project you own.";

        if (disk is not null && !disk.HasRoomFor(storage.Root, NormalizeHandler.WorkingCopyEstimateBytes(row.DurationMs)))
            return StorageUnavailable.Message;

        var jobs = queue ?? new JobQueue(db);
        var result = await jobs.SubmitAsync(ownerId, projectId, JobType.Normalize,
            NormalizeHandler.RequestKey(row.OriginalSha256), cancellation);
        return result.Error;
    }

    // A new project from a ready project's untouched original, as if it were uploaded again: its own copy of the file,
    // its own fresh transcript and suggestions. Nothing of the first project's decisions or exports is carried over.
    public async Task<ImportResult> DuplicateAsync(string ownerId, Guid projectId, string title, CancellationToken cancellation = default)
    {
        var row = await (
            from p in db.Projects.AsNoTracking()
            where p.Id == projectId && p.OwnerId == ownerId && p.State == SourceState.Ready && p.Lifecycle == ProjectLifecycle.Active
            join s in db.Sources.AsNoTracking() on p.Id equals s.ProjectId
            select new { s.DisplayName, s.OriginalPath }
        ).SingleOrDefaultAsync(cancellation);
        if (row?.OriginalPath is null || !File.Exists(row.OriginalPath))
            return Refused([new("", "Sign in or open a project you own.")]);   // ERR-004

        try
        {
            await using var original = new FileStream(row.OriginalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            // The owner already confirmed permission for this exact recording when they uploaded it.
            return await ImportAsync(ownerId, title, consent: true, row.DisplayName, original, cancellation);
        }
        catch (IOException)
        {
            return Refused([StorageUnavailable]);
        }
    }

    // ERR-001 field messages, shared with ImportViewModel's annotations so the form and the service say the same thing.
    public const string TitleRequired = "Enter a title.";
    public const int TitleMaxLength = 200;   // characters as typed, before trimming (FRD F-001)
    public const string TitleTooLong = "Enter a title of 200 characters or fewer.";
    public const string ConsentRequired = "Confirm you have permission to process this recording.";
    public const string RecordingRequired = "Choose an MP4 recording.";

    // The title and consent rules on their own. ImportViewModel's annotations apply the same rules to the form first;
    // this keeps them for every other caller.
    public static List<ImportError> CheckForm(string? title, bool consent)
    {
        var errors = new List<ImportError>();
        if (string.IsNullOrWhiteSpace(title)) errors.Add(new("Title", TitleRequired));
        else if (title.Length > TitleMaxLength) errors.Add(new("Title", TitleTooLong));
        if (!consent) errors.Add(new("Consent", ConsentRequired));
        return errors;
    }

    static readonly ImportError StorageUnavailable = new("", "Storage is unavailable. Your original has not been replaced.");   // ERR-003

    static ImportResult Refused(IReadOnlyList<ImportError> errors) => new(null, errors);

    // Returns null as soon as the upload passes the cap, so an oversized file is never read to the end.
    async Task<(long Bytes, string Sha256)?> CopyAndHashAsync(Stream input, string path, CancellationToken cancellation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellation)) > 0)
        {
            total += read;
            if (total > MaxBytes) return null;
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), cancellation);
        }
        return (total, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }
}

