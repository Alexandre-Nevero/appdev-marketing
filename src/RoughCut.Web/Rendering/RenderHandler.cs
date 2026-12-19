using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Rendering;

// F-006 render job. Renders only the current approved snapshot, checks the result, packages it in private
// staging, and publishes it in the job's success save only if the approval is still current then.
public sealed partial class RenderHandler(
    IOptions<LocalToolsOptions> tools, PrivateStorage storage, MediaProbe probe, DiskSpace disk, IServiceScopeFactory scopes)
    : IJobHandler
{
    const string CheckFields = "Check the highlighted fields or time ranges.";                       // ERR-001
    const string Changed = "This project changed. Review the current version.";                      // ERR-005
    const string Unavailable = "A local processing dependency is unavailable. Check setup.";        // ERR-006
    const string DidNotFinish = "Processing did not finish. No new completed export is available."; // ERR-009
    const string StorageUnavailable = "Storage is unavailable. Your original has not been replaced."; // ERR-003

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public JobType Type => JobType.Render;

    public async Task<JobOutcome> RunAsync(JobRun run, CancellationToken cancellation)
    {
        var options = tools.Value;
        if (!Exists(options.FfmpegPath) || !Exists(options.FfprobePath)) return JobOutcome.Failure(Unavailable, retryable: false);

        await run.ReportAsync("Checking the approval");
        var input = await InputAsync(run, cancellation);
        if (input is null) return JobOutcome.Failure(Changed, retryable: false);
        var facts = PlanSnapshot.Read(input.Approval.Snapshot);
        if (!RenderPlan.IsValid(facts.SourceMs, facts.Kept)) return JobOutcome.Failure(CheckFields, retryable: false);

        // The original must still be the exact file that was approved (FRD §6.2).
        if (input.SourcePath is null || !File.Exists(input.SourcePath)
            || await HashAsync(input.SourcePath, cancellation) != facts.SourceSha256)
            return JobOutcome.Failure(Changed, retryable: false);

        // ERR-003 before writing: room for the rough cut and its package copy, each at most about the source's size.
        var sourceBytes = new FileInfo(input.SourcePath).Length;
        if (!disk.HasRoomFor(storage.Root, 2 * sourceBytes)) return JobOutcome.Failure(StorageUnavailable, retryable: false);

        var work = Path.Combine(storage.Root, "jobs", run.JobId.ToString("N"));
        var staged = Path.Combine(storage.Root, "exports", ".staging", run.JobId.ToString("N"));
        var keepStaged = false;
        Directory.CreateDirectory(work);
        Directory.CreateDirectory(staged);
        try
        {
            await run.ReportAsync("Rendering");
            var video = Path.Combine(staged, ExportService.VideoName);
            var rendered = await ToolProcess.RunAsync(options.FfmpegPath!,
                ["-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-i", input.SourcePath,
                 "-filter_complex", RenderPlan.Filter(facts.Kept, input.Height), "-map", "[v]", "-map", "[a]",
                 "-c:v", "libx264", "-preset", "veryfast", "-pix_fmt", "yuv420p",
                 "-c:a", "aac", "-b:a", "128k", "-movflags", "+faststart", video],
                run.Log, cancellation, watch: run.Tools);
            if (rendered != 0 || !File.Exists(video)) return JobOutcome.Failure(DidNotFinish, retryable: false);

            // Exit code alone is not enough (BR-006): probe it, compare the duration, and decode all of it.
            await run.ReportAsync("Checking the output");
            var expectedMs = PlanMath.Total(facts.Kept);
            if (!await ValidAsync(video, expectedMs, options.FfmpegPath!, run.Log, run.Tools, cancellation))
                return JobOutcome.Failure(DidNotFinish, retryable: false);

            await run.ReportAsync("Packaging");
            var exportId = Guid.NewGuid();
            try
            {
                await PackageAsync(staged, video, exportId, run, input, facts, expectedMs, options.FfmpegPath!, cancellation);
            }
            catch (IOException)
            {
                run.Log.Append("Packaging failed after a valid render.");
                return JobOutcome.Failure(DidNotFinish, retryable: true);   // a retryable packaging failure, no broken ZIP
            }

            keepStaged = true;
            // Named after the job, so deletion can find it even if a crash interrupted publication (F-008).
            var final = Path.Combine(storage.Root, "exports", run.JobId.ToString("N"));
            return JobOutcome.Success(
                publish: db => PublishAsync(db, run, input.Approval, exportId, expectedMs, staged, final, input.Height),
                discard: () => { Delete(staged); Delete(final); return Task.CompletedTask; });
        }
        finally
        {
            Delete(work);
            if (!keepStaged) Delete(staged);
        }
    }

    // Runs inside the runner's success transaction: the approval must still be current at this moment.
    static async Task PublishAsync(ApplicationDbContext db, JobRun run, Approval approval, Guid exportId, long outputMs,
        string staged, string final, int? height)
    {
        var current = await new PlanService(db).ApprovedSnapshotAsync(run.ProjectId);
        if (current?.Id != approval.Id) throw new PublishRefusedException(Changed);

        Directory.Move(staged, final);   // same volume: the folder appears whole or not at all
        db.Exports.Add(new ExportRecord
        {
            Id = exportId,
            ProjectId = run.ProjectId,
            JobId = run.JobId,
            ApprovalId = approval.Id,
            PlanRevision = approval.PlanRevision,
            Digest = approval.Digest,
            OutputMs = outputMs,
            Height = height,
            Folder = final,
        });
    }

    sealed record RenderInput(Approval Approval, string? SourcePath, string? OriginalSha256, string? OriginalSummary,
        bool NormalizedWorkingCopy, string Title, TranscriptRevision? Transcript, int? Height = null);

    // The job names the approved digest; it must still be the project's current valid approval.
    async Task<RenderInput?> InputAsync(JobRun run, CancellationToken cancellation)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var key = await db.Jobs.AsNoTracking().Where(j => j.Id == run.JobId).Select(j => j.RequestKey).SingleAsync(cancellation);
        var approval = await scope.ServiceProvider.GetRequiredService<PlanService>().ApprovedSnapshotAsync(run.ProjectId, cancellation);
        if (approval is null || ExportService.ParseKey(key) is not { } named || named.Digest != approval.Digest) return null;

        var source = await db.Sources.AsNoTracking().Where(s => s.ProjectId == run.ProjectId)
            .Select(s => new { s.StoredPath, s.OriginalPath, s.OriginalSha256, s.OriginalSummary })
            .SingleAsync(cancellation);
        var title = await db.Projects.AsNoTracking().Where(p => p.Id == run.ProjectId).Select(p => p.Title).SingleAsync(cancellation);
        var transcript = approval.TranscriptRevision is { } number
            ? await db.TranscriptRevisions.AsNoTracking().Include(r => r.Lines)
                .SingleAsync(r => r.ProjectId == run.ProjectId && r.Number == number, cancellation)
            : null;
        var normalized = source.OriginalPath is not null && source.StoredPath is not null
            && !string.Equals(source.OriginalPath, source.StoredPath, StringComparison.OrdinalIgnoreCase);
        return new(approval, source.StoredPath, source.OriginalSha256, source.OriginalSummary, normalized, title, transcript,
            named.Height);
    }

    async Task<bool> ValidAsync(string video, long expectedMs, string ffmpeg, CappedLog log, ToolWatch? watch,
        CancellationToken cancellation)
    {
        var report = await probe.ProbeAsync(video, cancellation, watch);
        if (report is null)
        {
            log.Append("The rendered file could not be read.");
            return false;
        }
        var problems = RenderCheck.Problems(report, expectedMs);
        foreach (var problem in problems) log.Append(problem);
        if (problems.Count > 0) return false;

        var decodeLog = new CappedLog(maxBytes: 64 * 1024);
        var decoded = await ToolProcess.RunAsync(ffmpeg,
            ["-nostdin", "-hide_banner", "-v", "error", "-xerror", "-i", video, "-f", "null", "-"], decodeLog, cancellation,
            watch: watch);
        if (decoded != 0 || decodeLog.ToString().Trim().Length > 0)
        {
            log.Append("The render did not decode cleanly.");
            log.Append(decodeLog.ToString());
            return false;
        }
        return true;
    }

    async Task PackageAsync(string staged, string video, Guid exportId, JobRun run, RenderInput input, SnapshotFacts facts,
        long outputMs, string ffmpeg, CancellationToken cancellation)
    {
        var map = RenderPlan.Map(facts.Kept);
        var transcript = input.Transcript;
        var manifest = new
        {
            format = "roughcut-export/1",
            exportId,
            jobId = run.JobId,
            planRevision = facts.PlanRevision,
            approval = new { id = input.Approval.Id, digest = input.Approval.Digest, approvedAtUtc = input.Approval.ApprovedAtUtc },
            source = new
            {
                sha256 = facts.SourceSha256,
                durationMs = facts.SourceMs,
                workingCopy = input.NormalizedWorkingCopy,
                originalSha256 = input.OriginalSha256 ?? facts.SourceSha256,
                originalSummary = input.OriginalSummary,
            },
            transcript = transcript is null
                ? (object)new { state = "unavailable" }
                : new { state = "ready", revision = transcript.Number, tool = transcript.Tool, toolVersion = transcript.ToolVersion,
                        model = transcript.Model, modelSha256 = transcript.ModelSha256, file = "transcript.json" },
            tools = new { ffmpeg = await FfmpegVersionAsync(ffmpeg, run.Tools, cancellation) },
            timeUnits = "integer milliseconds, half-open [start, end)",
            ranges = map.Select(r => new
            {
                sourceStartMs = r.SourceStartMs, sourceEndMs = r.SourceEndMs,
                outputStartMs = r.OutputStartMs, outputEndMs = r.OutputEndMs,
            }),
            removed = facts.Removed.Select(r => new { sourceStartMs = r.StartMs, sourceEndMs = r.EndMs }),
            outputDurationMs = outputMs,
            // Exactly what was approved, read back from the frozen snapshot: {} and [] before any analysis.
            settings = facts.Settings is { } frozen
                ? (object)new { analysis = frozen.Analysis, thresholdDbfs = frozen.ThresholdDbfs, minimumMs = frozen.MinimumMs, handleMs = frozen.HandleMs }
                : new { },
            decisions = facts.Decisions.Select(d => new
            {
                candidate = d.Candidate, kind = d.Kind, choice = d.Choice,
                removed = d.Removed.Select(r => new { sourceStartMs = r.StartMs, sourceEndMs = r.EndMs }),
                flagsAcknowledged = d.FlagsAcknowledged,
            }),
            warnings = new[]
            {
                "This is a rough cut: jump cuts may remain.",
                "Removals were chosen and approved by the owner; nothing here judges meaning.",
                "Transcript times are source times, not rough-cut times.",
            },
        };

        var package = Path.Combine(staged, ExportService.PackageName);
        await using (var file = new FileStream(package, FileMode.CreateNew))
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
        {
            zip.CreateEntryFromFile(video, ExportService.VideoName, CompressionLevel.NoCompression);
            await Write(zip, "manifest.json", JsonSerializer.Serialize(manifest, Indented));
            await Write(zip, "summary.txt", Summary(input, facts, map, outputMs));
            if (transcript is not null)
                await Write(zip, "transcript.json", JsonSerializer.Serialize(new
                {
                    format = "roughcut-transcript/1",
                    revision = transcript.Number,
                    language = transcript.Language,
                    timing = transcript.Timing,
                    lines = transcript.Lines.OrderBy(l => l.Index).Select(l => new
                    {
                        index = l.Index, startMs = l.StartMs, endMs = l.EndMs, available = l.Available,
                        text = l.Text, recognisedText = l.RawText, edited = l.Edited,
                    }),
                }, Indented));
        }
    }

    static string Summary(RenderInput input, SnapshotFacts facts, IReadOnlyList<MappedRange> map, long outputMs)
    {
        var text = new StringBuilder();
        text.AppendLine($"Rough cut of \"{input.Title}\"");
        text.AppendLine($"Approved plan revision {facts.PlanRevision}, approval {input.Approval.Id}");
        text.AppendLine($"Snapshot digest (SHA-256): {input.Approval.Digest}");
        text.AppendLine();
        text.AppendLine($"Source: {Timeline.Format((int)facts.SourceMs)} ({facts.SourceMs} ms)");
        if (input.NormalizedWorkingCopy)
        {
            text.AppendLine($"Rendered from a 30 fps working copy (original: {input.OriginalSummary ?? "normalized"}; SHA-256: {input.OriginalSha256}).");
        }
        text.AppendLine($"Rough cut: {Timeline.Format((int)outputMs)} ({outputMs} ms)");
        text.AppendLine($"Removed: {Timeline.Format((int)(facts.SourceMs - outputMs))} ({facts.SourceMs - outputMs} ms)");
        text.AppendLine();
        text.AppendLine("Removed ranges (source time):");
        if (facts.Removed.Count == 0) text.AppendLine("  none: the whole recording is kept");
        foreach (var r in facts.Removed) text.AppendLine($"  {Timeline.Format((int)r.StartMs)} to {Timeline.Format((int)r.EndMs)}");
        text.AppendLine();
        text.AppendLine("Kept ranges (source time -> rough-cut time):");
        foreach (var r in map)
            text.AppendLine($"  {Timeline.Format((int)r.SourceStartMs)} to {Timeline.Format((int)r.SourceEndMs)}"
                + $" -> {Timeline.Format((int)r.OutputStartMs)} to {Timeline.Format((int)r.OutputEndMs)}");
        text.AppendLine();
        text.AppendLine(input.Transcript is null ? "Transcript: unavailable." : $"Transcript: revision {input.Transcript.Number}, in transcript.json.");
        text.AppendLine("This is a rough cut: jump cuts may remain. Removals were approved by the owner; nothing here judges meaning.");
        return text.ToString();
    }

    static async Task Write(ZipArchive zip, string name, string content)
    {
        await using var entry = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        await entry.WriteAsync(Encoding.UTF8.GetBytes(content));
    }

    static async Task<string> HashAsync(string path, CancellationToken cancellation)
    {
        await using var file = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellation));
    }

    static async Task<string?> FfmpegVersionAsync(string ffmpeg, ToolWatch? watch, CancellationToken cancellation)
    {
        var log = new CappedLog(maxBytes: 4_096);
        await ToolProcess.RunAsync(ffmpeg, ["-hide_banner", "-version"], log, cancellation, watch: watch);
        var match = VersionPattern().Match(log.ToString());
        return match.Success ? match.Groups[1].Value : null;
    }

    static void Delete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (IOException) { }   // a leftover private folder is removed with the project (F-008)
    }

    static bool Exists(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    [GeneratedRegex(@"ffmpeg version (\S+)")]
    private static partial Regex VersionPattern();
}
