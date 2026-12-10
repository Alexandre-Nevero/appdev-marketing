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

    public async Task<JobOutcome> RunAsync(JobRun run, CancellationToken cancellation)
    {
        var options = tools.Value;
        if (!Exists(options.FfmpegPath) || !Exists(options.WhisperCliPath) || !Exists(options.WhisperModelPath))
            return JobOutcome.Failure(Unavailable, retryable: false);

        var source = await SourceAsync(run.ProjectId, cancellation);
        if (source is null) return JobOutcome.Failure(DidNotFinish, retryable: false);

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

            var version = await VersionAsync(options.WhisperCliPath!, run.Tools, cancellation);
            return JobOutcome.Success(db => PublishAsync(db, run, parsed, version, options));
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); }
            catch (IOException) { }   // a leftover private work folder is removed with the project (F-008)
        }
    }

    // Runs inside the runner's success save, so the revision exists only if the job really succeeded.
    static async Task PublishAsync(RoughCutDb db, JobRun run, WhisperResult parsed, string? version, LocalToolsOptions options)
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
            ModelSha256 = options.WhisperModelSha256,
            Language = parsed.Language ?? Language,
            Timing = "whisper.cpp segment offsets, milliseconds, approximate",
            Lines = [.. parsed.Lines.Select((line, index) => new TranscriptLine
            {
                Index = index,
                StartMs = line.StartMs,
                EndMs = line.EndMs,
                Available = line.Available,
                RawText = line.Text,
                Text = line.Text,
                LowConfidence = line.LowConfidence,
            })],
        });
    }

    async Task<(string Path, long DurationMs)?> SourceAsync(Guid projectId, CancellationToken cancellation)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RoughCutDb>();
        var source = await db.Sources.AsNoTracking().Where(s => s.ProjectId == projectId)
            .Select(s => new { s.StoredPath, s.DurationMs }).SingleOrDefaultAsync(cancellation);
        return source?.StoredPath is { } path && File.Exists(path) ? (path, source.DurationMs) : null;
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
