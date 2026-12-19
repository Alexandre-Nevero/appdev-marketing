using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;

namespace RoughCut.Web.Transcription;

// F-002 transcription job: extract the audio with FFmpeg, run whisper.cpp, read its times and words,
// and publish a new transcript revision. Works in a private per-job folder that is always removed.
public sealed partial class TranscribeHandler(
    IOptions<LocalToolsOptions> tools, PrivateStorage storage, IServiceScopeFactory scopes) : IJobHandler
{
    public const string Language = "en";   // PRD §2: English talking-head recordings in this version

    const string Unavailable = "A local processing dependency is unavailable. Check setup.";              // ERR-006
    const string DidNotFinish = "Processing did not finish. No new completed export is available.";      // ERR-009
    const string NothingUsable = "No usable transcript was produced. Manual review still works.";

    public JobType Type => JobType.Transcribe;

    // Source, actual model checksum and language: a different model file is a different request.
    public static string RequestKey(string sourceSha256, string? modelSha256) =>
        $"transcribe:{sourceSha256}:{modelSha256 ?? "no-model"}:{Language}";

    public async Task<JobOutcome> RunAsync(JobRun run, CancellationToken cancellation)
    {
        var options = tools.Value;
        if (!Exists(options.FfmpegPath) || !Exists(options.WhisperCliPath) || !Exists(options.WhisperModelPath))
            return JobOutcome.Failure(Unavailable, retryable: false);

        var (source, requestKey) = await SourceAsync(run, cancellation);
        if (source is null) return JobOutcome.Failure(DidNotFinish, retryable: false);

        // FRD §5.1: run only the model that was asked for and configured, and record what really ran. Checked before
        // any tool starts; the file stays held (no swap or change) until whisper has exited.
        FileStream heldModel;
        string modelSha256;
        try
        {
            (heldModel, modelSha256) = await WhisperModel.HoldAsync(options.WhisperModelPath!, cancellation);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return JobOutcome.Failure(Unavailable, retryable: false);
        }
        await using var _ = heldModel;
        if (!WhisperModel.Expected(options.WhisperModelSha256, modelSha256) || !Requested(requestKey, source.Value.Sha256, modelSha256))
        {
            run.Log.Append("The Whisper model file is not the model this transcription was requested with.");
            return JobOutcome.Failure(Unavailable, retryable: false);
        }

        var work = Path.Combine(storage.Root, "jobs", run.JobId.ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            await run.ReportAsync("Extracting audio");
            var audio = Path.Combine(work, "audio.wav");
            var extracted = await ToolProcess.RunAsync(options.FfmpegPath!,
                ["-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-i", source.Value.Path,
                 "-vn", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", audio],
                run.Log, cancellation, watch: run.Tools);
            if (extracted != 0) return JobOutcome.Failure(DidNotFinish, retryable: false);

            await run.ReportAsync("Transcribing");
            var output = Path.Combine(work, "transcript");
            var transcribed = await ToolProcess.RunAsync(options.WhisperCliPath!,
                ["-m", options.WhisperModelPath!, "-f", audio, "-l", Language, "-ojf", "-of", output, "-np"],   // -ojf adds word scores
                run.Log, cancellation, watch: run.Tools);
            if (transcribed != 0 || !File.Exists(output + ".json")) return JobOutcome.Failure(DidNotFinish, retryable: false);

            var parsed = WhisperTranscript.Parse(await File.ReadAllTextAsync(output + ".json", cancellation), source.Value.DurationMs);
            if (parsed is null) return JobOutcome.Failure(DidNotFinish, retryable: false);
            if (!parsed.Lines.Any(l => l.Available)) return JobOutcome.Failure(NothingUsable, retryable: false);

            // Where a take may start or end: in the quietest moment near each word's edge, found in the extracted audio.
            var levels = WordTimes.Levels(await File.ReadAllBytesAsync(audio, cancellation));
            var words = WordTimes.Place(parsed.Lines, levels, source.Value.DurationMs);

            var version = await VersionAsync(options.WhisperCliPath!, run.Tools, cancellation);
            return JobOutcome.Success(db => PublishAsync(db, run, parsed, words, version, options, modelSha256));
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); }
            catch (IOException) { }   // a leftover private work folder is removed with the project (F-008)
        }
    }

    // The job was requested for this source and this model file. A job queued by an older version named the model by
    // its configured checksum (any letter case) or as "unrecorded-model"; such a job runs the verified current model,
    // and the transcript records that model's actual checksum.
    static bool Requested(string requestKey, string sourceSha256, string modelSha256)
    {
        var parts = requestKey.Split(':');
        return parts is ["transcribe", var source, var model, Language] && source == sourceSha256
            && (string.Equals(model, modelSha256, StringComparison.OrdinalIgnoreCase) || model == "unrecorded-model");
    }

    // Runs inside the runner's success save, so the revision exists only if the job really succeeded.
    static async Task PublishAsync(ApplicationDbContext db, JobRun run, WhisperResult parsed,
        IReadOnlyList<IReadOnlyList<TranscriptWord>?> words, string? version, LocalToolsOptions options, string modelSha256)
    {
        var last = await db.TranscriptRevisions.Where(r => r.ProjectId == run.ProjectId).MaxAsync(r => (int?)r.Number) ?? 0;
        // A new transcript replaces the words repeated-take suggestions compared.
        var repeats = await db.Candidates
            .Where(c => c.ProjectId == run.ProjectId && !c.Superseded && c.Kind == CandidateKind.Repeat)
            .Select(c => c.Id).ToListAsync();
        await Plans.PlanService.SupersedeAsync(db, run.ProjectId, repeats);
        db.TranscriptRevisions.Add(new TranscriptRevision
        {
            ProjectId = run.ProjectId,
            Number = last + 1,
            JobId = run.JobId,
            Tool = "whisper.cpp",
            ToolVersion = version,
            Model = Path.GetFileName(options.WhisperModelPath!),
            ModelSha256 = modelSha256,   // of the file that ran, never the configured value
            Language = parsed.Language ?? Language,
            Timing = "whisper.cpp segment and token offsets, milliseconds, approximate",
            Lines = [.. parsed.Lines.Select((line, index) => new TranscriptLine
            {
                Index = index,
                StartMs = line.StartMs,
                EndMs = line.EndMs,
                Available = line.Available,
                RawText = line.Text,
                Text = line.Text,
                LowConfidence = line.LowConfidence,
                Words = WordTimes.Serialize(words[index]),
            })],
        });
    }

    async Task<((string Path, long DurationMs, string Sha256)? Source, string RequestKey)> SourceAsync(JobRun run,
        CancellationToken cancellation)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var key = await db.Jobs.AsNoTracking().Where(j => j.Id == run.JobId).Select(j => j.RequestKey).SingleAsync(cancellation);
        var source = await db.Sources.AsNoTracking().Where(s => s.ProjectId == run.ProjectId)
            .Select(s => new { s.StoredPath, s.DurationMs, s.Sha256 }).SingleOrDefaultAsync(cancellation);
        return (source?.StoredPath is { } path && File.Exists(path) ? (path, source.DurationMs, source.Sha256) : null, key);
    }

    static async Task<string?> VersionAsync(string whisper, ToolWatch? watch, CancellationToken cancellation)
    {
        var log = new CappedLog(maxBytes: 4_096);
        await ToolProcess.RunAsync(whisper, ["--version"], log, cancellation, watch: watch);
        var match = VersionPattern().Match(log.ToString());
        return match.Success ? match.Groups[1].Value : null;
    }

    static bool Exists(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path);

    [GeneratedRegex(@"version:?\s*(\d+\.\d+(?:\.\d+)?)")]
    private static partial Regex VersionPattern();
}
