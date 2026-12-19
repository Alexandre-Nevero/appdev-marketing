using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Jobs;

public enum StepState { Waiting, Active, Done, Skipped, Failed }

// One stage of the first pass as the processing screen shows it. Fraction is real progress reported by a tool, or null
// when the tool does not say (then the screen shows the stage without a percentage, never an invented one).
public sealed record PipelineStep(string Key, string Label, StepState State, string? Detail = null, double? Fraction = null);

// Where a project is between upload and review. Ready: the first analysis finished, so the editor opens. Retry names
// what the owner can ask for again after a failure: "normalize" or "analyze".
public sealed record ProjectProgress(Guid Id, string Title, SourceState State, IReadOnlyList<PipelineStep> Steps, bool Ready,
    string? Error = null, string? Retry = null, int Suggestions = 0)
{
    public PipelineStep? Current => Steps.FirstOrDefault(s => s.State is StepState.Active or StepState.Failed)
        ?? Steps.FirstOrDefault(s => s.State == StepState.Waiting);
}

// Reads each project's jobs into the five stages: reading the video (import and the working copy), transcribing speech,
// finding long pauses, finding repeated takes and extra footage, preparing suggestions. Analysis runs its detectors in
// that order and reports each stage, so the screen follows the real work.
public sealed class ProgressService(ApplicationDbContext db, IOptions<LocalToolsOptions> tools, IConfiguration configuration)
{
    // With automatic analysis off, the owner starts analysis from the editor, so a ready source opens it at once.
    bool AutoAnalyze => configuration.GetValue("Jobs:AutoAnalyze", true);

    public async Task<ProjectProgress?> ForProjectAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var all = await ForProjectsAsync(ownerId, [projectId], cancellation);
        return all.GetValueOrDefault(projectId);
    }

    public async Task<Dictionary<Guid, ProjectProgress>> ForProjectsAsync(string ownerId, IReadOnlyCollection<Guid> projectIds,
        CancellationToken cancellation = default)
    {
        var rows = await (from project in db.Projects.AsNoTracking()
                          join source in db.Sources.AsNoTracking() on project.Id equals source.ProjectId
                          where projectIds.Contains(project.Id) && project.OwnerId == ownerId
                                && project.Lifecycle == ProjectLifecycle.Active
                          select new { project.Id, project.Title, project.State, source.DurationMs, source.Rejection })
            .ToListAsync(cancellation);
        var ids = rows.Select(r => r.Id).ToList();
        var jobs = (await db.Jobs.AsNoTracking().Where(j => ids.Contains(j.ProjectId) && j.Type != JobType.Render)
                .Select(j => new { j.ProjectId, j.Type, j.State, j.Stage, j.ProcessedMs, j.Error, j.CreatedAtUtc })
                .ToListAsync(cancellation))
            .GroupBy(j => (j.ProjectId, j.Type)).ToDictionary(g => g.Key, g => g.OrderByDescending(j => j.CreatedAtUtc).First());
        var transcribed = (await db.TranscriptRevisions.AsNoTracking().Where(r => ids.Contains(r.ProjectId))
            .Select(r => r.ProjectId).Distinct().ToListAsync(cancellation)).ToHashSet();
        var runs = (await db.AnalysisRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId))
                .Select(r => new { r.ProjectId, r.Number, r.TranscriptRevision, Count = r.Candidates.Count(c => !c.Superseded) })
                .ToListAsync(cancellation))
            .GroupBy(r => r.ProjectId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Number).First());

        var result = new Dictionary<Guid, ProjectProgress>();
        foreach (var row in rows)
        {
            var normalize = jobs.GetValueOrDefault((row.Id, JobType.Normalize));
            var transcribe = jobs.GetValueOrDefault((row.Id, JobType.Transcribe));
            var analyze = jobs.GetValueOrDefault((row.Id, JobType.Analyze));
            var run = runs.GetValueOrDefault(row.Id);
            var steps = new List<PipelineStep>();
            string? error = null, retry = null;

            // 1. Reading the video: upload, format check, and the working copy when one is needed.
            switch (row.State)
            {
                case SourceState.Uploading or SourceState.Validating:
                    steps.Add(new("read", "Reading the video", StepState.Active, "Checking the format"));
                    break;
                case SourceState.Preparing when normalize?.State is JobState.Failed or JobState.Cancelled:
                    error = normalize.State == JobState.Failed ? normalize.Error : "Preparation was cancelled.";
                    retry = "normalize";
                    steps.Add(new("read", "Reading the video", StepState.Failed, error));
                    break;
                case SourceState.Preparing:
                    steps.Add(new("read", "Reading the video", StepState.Active,
                        normalize?.State == JobState.Running ? normalize.Stage ?? "Preparing a working copy" : "Waiting to start",
                        normalize?.ProcessedMs is { } done && row.DurationMs > 0 ? Math.Clamp((double)done / row.DurationMs, 0, 1) : null));
                    break;
                case SourceState.Rejected:
                    error = row.Rejection;
                    steps.Add(new("read", "Reading the video", StepState.Failed, row.Rejection));
                    break;
                default:
                    steps.Add(new("read", "Reading the video", StepState.Done, Timeline.Format((int)Math.Min(row.DurationMs, int.MaxValue))));
                    break;
            }
            var ready = row.State == SourceState.Ready;

            // 2. Transcribing speech.
            steps.Add(!ready ? new("transcribe", "Transcribing speech", StepState.Waiting)
                : transcribed.Contains(row.Id) ? new("transcribe", "Transcribing speech", StepState.Done)
                : transcribe?.State is JobState.Queued ? new("transcribe", "Transcribing speech", StepState.Active, "Waiting to start")
                : transcribe?.State is JobState.Running or JobState.CancelRequested
                    ? new("transcribe", "Transcribing speech", StepState.Active, transcribe.Stage ?? "Transcribing")
                : transcribe?.State is JobState.Failed or JobState.Cancelled
                    ? new("transcribe", "Transcribing speech", StepState.Skipped, "No transcript. Pauses are still found.")
                : !WhisperConfigured
                    ? new("transcribe", "Transcribing speech", StepState.Skipped, "whisper.cpp is not set up, so repeated takes are not compared.")
                : new("transcribe", "Transcribing speech", StepState.Waiting));

            // 3-5. One analysis job: low-volume spans, then extra footage and repeated takes, then the suggestions it saves.
            var stage = analyze?.State == JobState.Running ? analyze.Stage : null;
            var analysisFailed = run is null && analyze?.State is JobState.Failed or JobState.Cancelled;
            if (analysisFailed)
            {
                error ??= analyze!.State == JobState.Failed ? analyze.Error : "Finding suggestions was cancelled.";
                retry ??= "analyze";
            }
            StepState Stage(params string[] mine)
            {
                if (run is not null) return StepState.Done;
                if (analysisFailed) return StepState.Failed;
                if (stage is null) return StepState.Waiting;
                var order = new[] { "Measuring audio level", "Looking for extra footage", "Comparing takes" };
                var at = Array.IndexOf(order, stage);
                var first = mine.Min(m => Array.IndexOf(order, m));
                var last = mine.Max(m => Array.IndexOf(order, m));
                return at > last ? StepState.Done : at >= first ? StepState.Active : StepState.Waiting;
            }
            steps.Add(new("pauses", "Finding long pauses", Stage("Measuring audio level")));
            var noTranscript = run is not null && run.TranscriptRevision is null;
            steps.Add(noTranscript
                ? new("repeats", "Finding repeated takes", StepState.Skipped, "Needs a transcript")
                : new("repeats", "Finding repeated takes", Stage("Looking for extra footage", "Comparing takes")));
            steps.Add(run is not null
                ? new("suggestions", "Preparing suggestions", StepState.Done,
                    run.Count == 0 ? "Nothing to cut" : run.Count == 1 ? "1 suggestion" : $"{run.Count} suggestions")
                : new("suggestions", "Preparing suggestions", analysisFailed ? StepState.Failed : StepState.Waiting,
                    analysisFailed ? error : null));

            result[row.Id] = new(row.Id, row.Title, row.State, steps, ready && (run is not null || !AutoAnalyze), error, retry, run?.Count ?? 0);
        }
        return result;
    }

    bool WhisperConfigured =>
        !string.IsNullOrWhiteSpace(tools.Value.WhisperCliPath) && File.Exists(tools.Value.WhisperCliPath)
        && !string.IsNullOrWhiteSpace(tools.Value.WhisperModelPath) && File.Exists(tools.Value.WhisperModelPath);
}
