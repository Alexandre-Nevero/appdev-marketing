using System.Runtime.InteropServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Analysis;

// F-003 analysis job: low-volume spans from the audio level, and repeated-take pairs from the transcript
// words of confirmed takes. Everything it finds is a pending suggestion. One detector failing does not stop
// the other; the run records which one did not work and why.
public sealed class AnalysisHandler(IOptions<LocalToolsOptions> tools, PrivateStorage storage, IServiceScopeFactory scopes)
    : IJobHandler
{
    const int SampleRate = 16_000;
    const string Changed = "This project changed. Review the current version.";   // ERR-005

    public JobType Type => JobType.Analyze;

    sealed record SectionTakes(IReadOnlyList<ConfirmedTake> Takes);

    public async Task<JobOutcome> RunAsync(JobRun run, CancellationToken cancellation)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RoughCutDb>();
        var key = await db.Jobs.AsNoTracking().Where(j => j.Id == run.JobId).Select(j => j.RequestKey).SingleAsync(cancellation);
        var request = AnalysisRequest.Parse(key);
        var source = await db.Sources.AsNoTracking().SingleAsync(s => s.ProjectId == run.ProjectId, cancellation);
        if (source.Sha256 != request.SourceSha256) return JobOutcome.Failure(Changed, retryable: false);

        var notes = new List<string>();
        var candidates = new List<Candidate>();

        await run.ReportAsync("Measuring audio level");
        foreach (var span in await QuietAsync(run, source, request.Settings, notes, cancellation))
            candidates.Add(new Candidate
            {
                ProjectId = run.ProjectId,
                Kind = CandidateKind.Quiet,
                MeasuredStartMs = span.MeasuredStartMs,
                MeasuredEndMs = span.MeasuredEndMs,
                ProposedStartMs = span.ProposedStartMs,
                ProposedEndMs = span.ProposedEndMs,
            });

        await run.ReportAsync("Comparing takes");
        candidates.AddRange(await RepeatsAsync(db, run.ProjectId, request.TranscriptRevision, notes, cancellation));

        if (candidates.Count == 0)
            notes.Add("No suggestions: the whole recording stays kept unless you remove something yourself.");

        return JobOutcome.Success(publish: target => PublishAsync(target, run, request, notes, candidates));
    }

    // Runs inside the runner's success transaction: the inputs must still be the ones that were analysed.
    static async Task PublishAsync(RoughCutDb db, JobRun run, AnalysisRequest request, List<string> notes, List<Candidate> candidates)
    {
        var transcript = await db.TranscriptRevisions.Where(r => r.ProjectId == run.ProjectId).MaxAsync(r => (int?)r.Number);
        if (transcript != request.TranscriptRevision
            || await AnalysisRequest.SectionsAsync(db, run.ProjectId, CancellationToken.None) != request.Sections)
            throw new PublishRefusedException(Changed);

        // Older suggestions are superseded, not overwritten; their decisions stop applying (material is kept).
        var older = await db.Candidates.Where(c => c.ProjectId == run.ProjectId && !c.Superseded).Select(c => c.Id).ToListAsync();
        await PlanService.SupersedeAsync(db, run.ProjectId, older);
        await PlanService.RevokeApprovalsAsync(db, run.ProjectId);

        var number = (await db.AnalysisRuns.Where(r => r.ProjectId == run.ProjectId).MaxAsync(r => (int?)r.Number) ?? 0) + 1;
        db.AnalysisRuns.Add(new AnalysisRun
        {
            ProjectId = run.ProjectId,
            Number = number,
            JobId = run.JobId,
            ThresholdDbfs = request.Settings.ThresholdDbfs,
            MinimumMs = request.Settings.MinimumMs,
            HandleMs = request.Settings.HandleMs,
            TranscriptRevision = request.TranscriptRevision,
            Notes = notes,
            Candidates = candidates,
        });
    }

    async Task<IReadOnlyList<QuietSpan>> QuietAsync(JobRun run, Source source, DetectorSettings settings, List<string> notes,
        CancellationToken cancellation)
    {
        var ffmpeg = tools.Value.FfmpegPath;
        if (string.IsNullOrWhiteSpace(ffmpeg) || !File.Exists(ffmpeg))
        {
            notes.Add("Low-volume detector did not run: FFmpeg is unavailable. Check setup.");
            return [];
        }
        if (source.StoredPath is null || !File.Exists(source.StoredPath))
        {
            notes.Add("Low-volume detector did not run: the original recording is missing.");
            return [];
        }

        var work = Path.Combine(storage.Root, "jobs", run.JobId.ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var pcm = Path.Combine(work, "audio.raw");
            var exit = await ToolProcess.RunAsync(ffmpeg,
                ["-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-i", source.StoredPath,
                 "-vn", "-ac", "1", "-ar", SampleRate.ToString(), "-f", "s16le", pcm],
                run.Log, cancellation, watch: run.Tools);
            if (exit != 0 || !File.Exists(pcm))
            {
                notes.Add("Low-volume detector failed: the audio could not be read.");
                return [];
            }
            var bytes = await File.ReadAllBytesAsync(pcm, cancellation);
            return QuietDetector.Find(MemoryMarshal.Cast<byte, short>(bytes), SampleRate, source.DurationMs, settings);
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); }
            catch (IOException) { }   // a leftover private work folder is removed with the project (F-008)
        }
    }

    // Compares each confirmed take with up to 3 earlier takes of the same section (Q:matching).
    static async Task<List<Candidate>> RepeatsAsync(RoughCutDb db, Guid projectId, int? transcriptRevision, List<string> notes,
        CancellationToken cancellation)
    {
        if (transcriptRevision is null)
        {
            notes.Add("No transcript: repeated takes were not compared. Low-volume and manual review still work.");
            return [];
        }
        var sections = await db.Sections.AsNoTracking().Include(s => s.Takes)
            .Where(s => s.ProjectId == projectId).ToListAsync(cancellation);
        if (sections.Count == 0)
        {
            notes.Add("No confirmed sections: repeated takes were not compared.");
            return [];
        }
        var lines = await db.TranscriptRevisions.AsNoTracking()
            .Where(r => r.ProjectId == projectId && r.Number == transcriptRevision)
            .SelectMany(r => r.Lines).Where(l => l.Available).ToListAsync(cancellation);

        var candidates = new List<Candidate>();
        foreach (var section in sections)
        {
            var takes = section.Takes.OrderBy(t => t.StartMs).ToList();
            // A take's words: the usable transcript lines that lie wholly inside it, in order.
            var texts = takes.Select(t => string.Join(' ', lines
                .Where(l => l.StartMs >= t.StartMs && l.EndMs <= t.EndMs).OrderBy(l => l.Index).Select(l => l.Text))).ToList();
            foreach (var pair in Lexical.Pairs(texts))
            {
                var (earlier, later) = (takes[pair.Earlier], takes[pair.Later]);
                candidates.Add(new Candidate
                {
                    ProjectId = projectId,
                    Kind = CandidateKind.Repeat,
                    EarlierTakeId = earlier.Id,
                    LaterTakeId = later.Id,
                    EarlierStartMs = earlier.StartMs,
                    EarlierEndMs = earlier.EndMs,
                    LaterStartMs = later.StartMs,
                    LaterEndMs = later.EndMs,
                    Similarity = pair.Similarity,
                    EarlierText = texts[pair.Earlier],
                    LaterText = texts[pair.Later],
                    Flags = [.. Lexical.Flags(texts[pair.Earlier], texts[pair.Later])],
                });
            }
        }
        return candidates;
    }
}
