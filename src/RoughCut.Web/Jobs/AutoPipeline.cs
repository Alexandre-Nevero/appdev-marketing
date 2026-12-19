using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Jobs;

// Takes a newly prepared recording through the first pass without the owner pressing anything: transcribe it, group the
// phrases the transcript says more than once, then find suggestions. It only asks for work the owner could ask for on the
// review screen, once per project; every result is still a pending suggestion (BR-001). A recording whose transcript
// cannot be made (no whisper.cpp, or it failed) is still analysed for pauses. Runs from the job worker between jobs.
public sealed class AutoPipeline(ApplicationDbContext db, TranscriptService transcripts, SectionService sections,
    AnalysisService analysis, IOptions<LocalToolsOptions> tools, ILogger<AutoPipeline> logger)
{
    // Ready projects whose first analysis was never asked for. Returns how many advanced a step.
    public async Task<int> AdvanceAllAsync(CancellationToken cancellation = default)
    {
        var waiting = await db.Projects.AsNoTracking()
            .Where(p => p.State == SourceState.Ready && p.Lifecycle == ProjectLifecycle.Active
                && !db.Jobs.Any(j => j.ProjectId == p.Id && j.Type == JobType.Analyze)
                && !db.AnalysisRuns.Any(r => r.ProjectId == p.Id))
            .Select(p => new { p.Id, p.OwnerId }).ToListAsync(cancellation);
        var advanced = 0;
        foreach (var project in waiting)
        {
            if (await AdvanceAsync(project.OwnerId, project.Id, cancellation)) advanced++;
        }
        return advanced;
    }

    // One step for one project; false when it is waiting on a job or has nothing left to do.
    public async Task<bool> AdvanceAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var transcript = await transcripts.CurrentAsync(ownerId, projectId, cancellation);
        if (transcript is null) return false;

        if (transcript.State == TranscriptState.Unavailable && WhisperConfigured)
        {
            var asked = await db.Jobs.AnyAsync(j => j.ProjectId == projectId && j.Type == JobType.Transcribe, cancellation);
            if (!asked)
            {
                var submitted = await transcripts.RequestAsync(ownerId, projectId, cancellation);
                if (submitted.Error is null) return true;
                logger.LogInformation("Automatic transcription was not started: {Error}", submitted.Error);
                // falls through: analyse without a transcript
            }
        }
        if (transcript.State is TranscriptState.Queued or TranscriptState.Running) return false;

        if (transcript.State == TranscriptState.Ready)
            await sections.ConfirmAllProposalsAsync(ownerId, projectId, cancellation);

        var result = await analysis.RequestAsync(ownerId, projectId, DetectorSettings.Default, cancellation);
        if (result.Error is not null) logger.LogInformation("Automatic analysis was not started: {Error}", result.Error);
        return result.Error is null;
    }

    bool WhisperConfigured =>
        !string.IsNullOrWhiteSpace(tools.Value.WhisperCliPath) && File.Exists(tools.Value.WhisperCliPath)
        && !string.IsNullOrWhiteSpace(tools.Value.WhisperModelPath) && File.Exists(tools.Value.WhisperModelPath);
}
