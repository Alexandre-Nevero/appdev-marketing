using RoughCut.Web.Data;
using System.Security.Cryptography;
using RoughCut.Web.Models;


namespace RoughCut.Web.Media;

// One problem with the import form. Field is "Title", "Consent", "Recording", or "" for the whole form.
public sealed record ImportError(string Field, string Message);

// ProjectId is set when a project was created (Ready or Rejected); Errors when the form was refused.
public sealed record ImportResult(Guid? ProjectId, IReadOnlyList<ImportError> Errors);

// F-001: stream the upload into private staging, hash it, probe it, check it, then keep or discard it.
public sealed class ImportService(RoughCutDb db, PrivateStorage storage, MediaProbe probe, DiskSpace? disk = null)
{
    public long MaxBytes { get; private init; } = 1_073_741_824;   // FRD Q:input: 1 GiB

    // Tests use a small cap instead of writing a gigabyte to disk.
    public ImportService WithMaxBytes(long maxBytes) => new(db, storage, probe, disk) { MaxBytes = maxBytes };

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
        try
        {
            var copied = await CopyAndHashAsync(upload, staging, cancellation);
            if (copied is null)
                return Refused([new("Recording", "This recording is outside the supported format. It is larger than 1 GiB.")]);
            var (bytes, sha256) = copied.Value;

            var report = await probe.ProbeAsync(staging, cancellation);
            var check = report is null
                ? new FormatCheck(null, "This recording is outside the supported format. It could not be read as a video file.")
                : MediaFormat.Check(report);

            var project = new Project
            {
                OwnerId = ownerId,
                Title = title!.Trim(),
                ConsentedAtUtc = DateTime.UtcNow,
                CreatedAtUtc = DateTime.UtcNow,
                State = check.Supported ? SourceState.Ready : SourceState.Rejected,
            };
            var source = new Source
            {
                ProjectId = project.Id,
                DisplayName = Path.GetFileName(fileName.Replace('\\', '/')),
                Sha256 = sha256,
                Bytes = bytes,
                Rejection = check.Rejection,
                Notes = [.. check.Notes],
            };

            if (check.Facts is { } facts)
            {
                source.DurationMs = (long)facts.Duration.TotalMilliseconds;
                (source.VideoCodec, source.AudioCodec) = (facts.VideoCodec, facts.AudioCodec);
                (source.Width, source.Height, source.FramesPerSecond) = (facts.Width, facts.Height, facts.FramesPerSecond);

                // Keep the original byte for byte, under a generated name, never the uploaded one.
                var folder = Path.Combine(storage.Root, "sources", project.Id.ToString("N"));
                Directory.CreateDirectory(folder);
                source.StoredPath = Path.Combine(folder, "original.mp4");
                File.Move(staging, source.StoredPath);
            }

            db.Projects.Add(project);
            db.Sources.Add(source);
            // PRD §6.5: saved together with the project, so the event and the project never disagree.
            db.Events.Add(new AppEvent
            {
                Kind = check.Supported ? EventKind.ImportValidated : EventKind.ImportRejected,
                OwnerId = ownerId,
                ProjectId = project.Id,
                DurationMs = started.ElapsedMilliseconds,
            });
            await db.SaveChangesAsync(cancellation);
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
        }
    }

    // The title and consent rules on their own, so the page can report them even when no file was chosen.
    public static List<ImportError> CheckForm(string? title, bool consent)
    {
        var errors = new List<ImportError>();
        if (string.IsNullOrWhiteSpace(title)) errors.Add(new("Title", "Enter a title."));
        if (!consent) errors.Add(new("Consent", "Confirm you have permission to process this recording."));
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

