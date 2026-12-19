using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Media;

// F-001 Normalize job: converts an accepted recording on the tested list into a private 30 fps H.264/AAC
// BT.709 working copy, verifies it against MediaFormat.Check unchanged (BR-006), and promotes the project
// from Preparing to Ready. The uploaded original is never modified.
public sealed class NormalizeHandler(
    IOptions<LocalToolsOptions> tools, PrivateStorage storage, MediaProbe probe, DiskSpace disk, IServiceScopeFactory scopes)
    : IJobHandler
{
    const string Changed = "This project changed. Review the current version.";                      // ERR-005
    const string Unavailable = "A local processing dependency is unavailable. Check setup.";        // ERR-006
    const string DidNotFinish = "Processing did not finish. The video could not be prepared.";       // ERR-009
    const string StorageUnavailable = "Storage is unavailable. Your original has not been replaced."; // ERR-003

    public JobType Type => JobType.Normalize;

    // 8 Mbit/s = 1 MB/s (at most ~600 MB for a 10-minute recording).
    public static long WorkingCopyEstimateBytes(long durationMs) => Math.Max(0, durationMs) * 1_000L;

    public static string RequestKey(string originalSha256) => $"normalize:{originalSha256}";

    public async Task<JobOutcome> RunAsync(JobRun run, CancellationToken cancellation)
    {
        var options = tools.Value;
        if (!Exists(options.FfmpegPath) || !Exists(options.FfprobePath))
            return JobOutcome.Failure(Unavailable, retryable: false);

        await run.ReportAsync("Checking the original");
        var input = await InputAsync(run.ProjectId, cancellation);
        if (input is null) return JobOutcome.Failure(Changed, retryable: false);

        if (string.IsNullOrWhiteSpace(input.OriginalPath) || !File.Exists(input.OriginalPath)
            || await HashAsync(input.OriginalPath, cancellation) != input.OriginalSha256)
            return JobOutcome.Failure(Changed, retryable: false);

        var originalReport = await probe.ProbeAsync(input.OriginalPath, cancellation, run.Tools);
        if (originalReport is null) return JobOutcome.Failure(DidNotFinish, retryable: false);
        var importCheck = MediaFormat.CheckImport(originalReport);
        if (!importCheck.Accepted) return JobOutcome.Failure(importCheck.Rejection ?? DidNotFinish, retryable: false);

        if (!disk.HasRoomFor(storage.Root, WorkingCopyEstimateBytes(originalReport.DurationMs)))
            return JobOutcome.Failure(StorageUnavailable, retryable: false);

        var work = Path.Combine(storage.Root, "jobs", run.JobId.ToString("N"));
        var working = Path.Combine(work, "working.mp4");
        var finalFolder = Path.GetDirectoryName(input.OriginalPath)!;
        var finalPath = Path.Combine(finalFolder, "working.mp4");
        var keepWork = false;
        Directory.CreateDirectory(work);
        try
        {
            await run.ReportAsync("Preparing working copy", 0);
            var videoStream = originalReport.Streams.First(s => s.Type == "video");
            var args = BuildArguments(input.OriginalPath, working, videoStream);

            long lastReportedMs = -1;
            var exit = await ToolProcess.RunAsync(options.FfmpegPath!, args, run.Log, cancellation, watch: run.Tools,
                onOutput: line =>
                {
                    if (TryParseProgressMs(line, out var ms) && ms - lastReportedMs >= 1_000)
                    {
                        lastReportedMs = ms;
                        _ = run.ReportAsync("Preparing working copy", Math.Min(ms, originalReport.DurationMs));
                    }
                });
            if (exit != 0 || !File.Exists(working))
                return JobOutcome.Failure(DidNotFinish, retryable: true);

            // BR-006: exit code alone is not enough. Probe the working copy and require MediaFormat.Check to pass unchanged.
            await run.ReportAsync("Checking the working copy", originalReport.DurationMs);
            var workingReport = await probe.ProbeAsync(working, cancellation, run.Tools);
            var checkedWorking = workingReport is null ? null : MediaFormat.Check(workingReport);
            if (checkedWorking is not { Supported: true, Facts: { } facts })
            {
                run.Log.Append(checkedWorking?.Rejection ?? "The working copy could not be read.");
                return JobOutcome.Failure(DidNotFinish, retryable: false);
            }

            var workingBytes = new FileInfo(working).Length;
            var workingSha256 = await HashAsync(working, cancellation);

            keepWork = true;
            return JobOutcome.Success(
                publish: db => PublishAsync(db, run.ProjectId, input.OwnerId, working, finalPath, workingBytes, workingSha256, facts),
                discard: () => { DeleteFile(working); DeleteFolder(work); return Task.CompletedTask; });
        }
        finally
        {
            if (!keepWork) DeleteFolder(work);
        }
    }

    // Builds the fixed FFmpeg argument list for normalizing an accepted recording into the canonical
    // 30 fps H.264/AAC BT.709 limited-range MP4 working copy (FRD F-001, Q:input).
    public static IReadOnlyList<string> BuildArguments(string inputPath, string outputPath, ProbedStream video)
    {
        var swap = Math.Abs(video.Rotation) % 180 == 90;
        var dispW = swap ? video.Height : video.Width;
        var dispH = swap ? video.Width : video.Height;

        var needsScale = Math.Max(dispW, dispH) > 1920 || Math.Min(dispW, dispH) > 1080
            || (dispW % 2 != 0) || (dispH % 2 != 0);
        int targetW = dispW, targetH = dispH;
        if (Math.Max(dispW, dispH) > 1920 || Math.Min(dispW, dispH) > 1080)
        {
            var maxW = dispW >= dispH ? 1920 : 1080;
            var maxH = dispW >= dispH ? 1080 : 1920;
            var ratio = Math.Min((double)maxW / dispW, (double)maxH / dispH);
            targetW = Math.Max(2, (int)Math.Floor(dispW * ratio / 2.0) * 2);
            targetH = Math.Max(2, (int)Math.Floor(dispH * ratio / 2.0) * 2);
        }
        else if (needsScale)
        {
            targetW = Math.Max(2, dispW / 2 * 2);
            targetH = Math.Max(2, dispH / 2 * 2);
        }

        var isBt601 = MediaFormat.IsBt601(video.ColorSpace);
        var isFullRange = MediaFormat.IsFullRange(video);

        var filters = new List<string> { "setpts=PTS-STARTPTS", "fps=30" };
        if (isBt601)
            filters.Add($"scale={targetW}:{targetH}:in_color_matrix=bt601:out_color_matrix=bt709:out_range=tv");
        else if (isFullRange || needsScale)
            filters.Add($"scale={targetW}:{targetH}:out_range=tv");
        filters.Add("format=yuv420p");

        return
        [
            "-nostdin", "-hide_banner", "-loglevel", "error", "-progress", "pipe:1", "-y",
            "-i", inputPath,
            "-map", "0:v:0", "-map", "0:a:0", "-map_metadata", "-1", "-dn",
            "-vf", string.Join(",", filters),
            "-af", "asetpts=PTS-STARTPTS",
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "20", "-maxrate", "8M", "-bufsize", "16M",
            "-pix_fmt", "yuv420p",
            "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-color_range", "tv",
            "-c:a", "aac", "-b:a", "128k",
            "-movflags", "+faststart",
            outputPath,
        ];
    }

    internal static bool TryParseProgressMs(string line, out long ms)
    {
        ms = 0;
        if (line.StartsWith("out_time_us=", StringComparison.Ordinal)
            && long.TryParse(line["out_time_us=".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var us)
            && us >= 0)
        {
            ms = us / 1_000;
            return true;
        }
        if (line.StartsWith("out_time_ms=", StringComparison.Ordinal)
            && long.TryParse(line["out_time_ms=".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var raw)
            && raw >= 0)
        {
            // FFmpeg writes out_time_ms in microseconds despite the key name.
            ms = raw / 1_000;
            return true;
        }
        return false;
    }

    static async Task PublishAsync(ApplicationDbContext db, Guid projectId, string ownerId, string working, string finalPath,
        long bytes, string sha256, MediaFacts facts)
    {
        var project = await db.Projects.SingleOrDefaultAsync(
            p => p.Id == projectId && p.State == SourceState.Preparing && p.Lifecycle == ProjectLifecycle.Active);
        var source = await db.Sources.SingleOrDefaultAsync(s => s.ProjectId == projectId);
        if (project is null || source is null) throw new PublishRefusedException(Changed);

        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
        File.Move(working, finalPath, overwrite: true);
        DeleteFolder(Path.GetDirectoryName(working)!);

        source.StoredPath = finalPath;
        source.Sha256 = sha256;
        source.Bytes = bytes;
        source.DurationMs = (long)facts.Duration.TotalMilliseconds;
        (source.VideoCodec, source.AudioCodec) = (facts.VideoCodec, facts.AudioCodec);
        (source.Width, source.Height, source.FramesPerSecond) = (facts.Width, facts.Height, facts.FramesPerSecond);
        project.State = SourceState.Ready;

        db.Events.Add(new AppEvent
        {
            Kind = EventKind.ImportValidated,
            OwnerId = ownerId,
            ProjectId = projectId,
        });
    }

    sealed record NormalizeInput(string OwnerId, string? OriginalPath, string? OriginalSha256);

    async Task<NormalizeInput?> InputAsync(Guid projectId, CancellationToken cancellation)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = await (
            from p in db.Projects.AsNoTracking()
            where p.Id == projectId && p.State == SourceState.Preparing && p.Lifecycle == ProjectLifecycle.Active
            join s in db.Sources.AsNoTracking() on p.Id equals s.ProjectId
            select new NormalizeInput(p.OwnerId, s.OriginalPath, s.OriginalSha256)
        ).SingleOrDefaultAsync(cancellation);
        return row;
    }

    static async Task<string> HashAsync(string path, CancellationToken cancellation)
    {
        await using var file = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellation));
    }

    static bool Exists(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    static void DeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
    }

    static void DeleteFolder(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (IOException) { }
    }
}
