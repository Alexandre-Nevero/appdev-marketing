using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Transcription;

// What the review screens need: state, revision and lines (with nullable times, never invented zeros).
public sealed record TranscriptView(TranscriptState State, int? Revision, IReadOnlyList<TranscriptLine> Lines, string? Detail);

public sealed record CorrectionResult(int? Revision, string? Error);

// F-002 for the owner: ask for a transcript, read the current one, correct its words (US-002, US-003).
public sealed class TranscriptService(ApplicationDbContext db, JobQueue queue, IOptions<LocalToolsOptions> tools)
{
    const string NotYours = "Sign in or open a project you own.";                 // ERR-004
    const string Changed = "This project changed. Review the current version.";   // ERR-005
    const string CheckFields = "Check the highlighted fields or time ranges.";    // ERR-001
    const string Unavailable = "A local processing dependency is unavailable. Check setup.";   // ERR-006

    // Queues transcription. The same source, model and language again returns the same job (FRD §4). The model is
    // named by the checksum of the actual file, and a file that is not the configured model is refused (ERR-006).
    public async Task<SubmitResult> RequestAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var sha = await db.Sources.Where(s => s.ProjectId == projectId).Select(s => s.Sha256).SingleOrDefaultAsync(cancellation);
        if (sha is null) return new(null, NotYours);
        var model = await WhisperModel.ChecksumAsync(tools.Value.WhisperModelPath, cancellation);
        if (model is not null && !WhisperModel.Expected(tools.Value.WhisperModelSha256, model)) return new(null, Unavailable);
        var key = TranscribeHandler.RequestKey(sha, model);
        // A finished transcription counts only while it made the latest recognised transcript (corrections of it
        // keep it current); after another model's transcript it runs again.
        return await queue.SubmitAsync(ownerId, projectId, JobType.Transcribe, key, cancellation,
            stillCurrent: async done => await db.TranscriptRevisions.Where(r => r.ProjectId == projectId && r.JobId != null)
                .OrderByDescending(r => r.Number).Select(r => r.JobId).FirstOrDefaultAsync(cancellation) == done.Id);
    }

    // Null when the project is not the owner's (ERR-004 without revealing whether it exists).
    public async Task<TranscriptView?> CurrentAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        if (!await Owns(ownerId, projectId, cancellation)) return null;

        var revision = await Latest(projectId).AsNoTracking().FirstOrDefaultAsync(cancellation);
        if (revision is not null)
            return new(TranscriptState.Ready, revision.Number, [.. revision.Lines.OrderBy(l => l.Index)], null);

        var job = await db.Jobs.AsNoTracking()
            .Where(j => j.ProjectId == projectId && j.Type == JobType.Transcribe)
            .OrderByDescending(j => j.CreatedAtUtc).FirstOrDefaultAsync(cancellation);
        return job?.State switch
        {
            JobState.Queued => new(TranscriptState.Queued, null, [], job.Stage),
            JobState.Running or JobState.CancelRequested => new(TranscriptState.Running, null, [], job.Stage),
            JobState.Failed => new(TranscriptState.Failed, null, [], job.Error),
            _ => new(TranscriptState.Unavailable, null, [], null),   // never asked, or cancelled
        };
    }

    // A correction never changes a saved revision: it saves a new one with the edited words (US-002).
    // The recognised words (RawText) and the source times stay exactly as they were.
    public async Task<CorrectionResult> CorrectAsync(string ownerId, Guid projectId, int expectedRevision, int lineIndex,
        string text, CancellationToken cancellation = default)
    {
        if (!await Owns(ownerId, projectId, cancellation)) return new(null, NotYours);
        if (string.IsNullOrWhiteSpace(text)) return new(null, CheckFields);

        // One write transaction (WriteLock) from reading the current words to the save: no decision on a repeat suggestion
        // this correction supersedes can be saved in between (it would remove a range the page no longer shows).
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var current = await Latest(projectId).AsNoTracking().FirstOrDefaultAsync(cancellation);
        if (current is null || current.Number != expectedRevision) return new(null, Changed);
        if (current.Lines.All(l => l.Index != lineIndex)) return new(null, CheckFields);

        var next = new TranscriptRevision
        {
            ProjectId = projectId,
            Number = current.Number + 1,
            CorrectionOf = current.Number,
            Tool = current.Tool,
            ToolVersion = current.ToolVersion,
            Model = current.Model,
            ModelSha256 = current.ModelSha256,
            Language = current.Language,
            Timing = current.Timing,
            Lines = [.. current.Lines.OrderBy(l => l.Index).Select(l => new TranscriptLine
            {
                Index = l.Index,
                StartMs = l.StartMs,
                EndMs = l.EndMs,
                Available = l.Available,
                RawText = l.RawText,
                Text = l.Index == lineIndex ? text.Trim() : l.Text,
                Edited = l.Edited || l.Index == lineIndex,
                LowConfidence = l.LowConfidence,   // describes what whisper heard (RawText), so it carries over
                Words = l.Index == lineIndex ? null : l.Words,   // the corrected words have no recognised times
            })],
        };
        db.TranscriptRevisions.Add(next);
        await Plans.PlanService.RevokeApprovalsAsync(db, projectId, cancellation);   // text edits revoke approval (F-005)
        // Repeated-take suggestions compared the old words: they are superseded, not silently kept (F-002).
        var repeats = await db.Candidates
            .Where(c => c.ProjectId == projectId && !c.Superseded && c.Kind == CandidateKind.Repeat)
            .Select(c => c.Id).ToListAsync(cancellation);
        await Plans.PlanService.SupersedeAsync(db, projectId, repeats, cancellation);
        try
        {
            // Deleted while this correction was prepared: never write private text back (F-008).
            if (!await db.SaveIfActiveAsync(projectId, cancellation)) return new(null, NotYours);
            await transaction.CommitAsync(cancellation);
            return new(next.Number, null);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();   // the failed revision and its revocations stay unsaved
            return new(null, Changed);   // another correction saved this revision number first
        }
    }

    Task<bool> Owns(string ownerId, Guid projectId, CancellationToken cancellation) =>
        db.Projects.AnyAsync(p => p.Id == projectId && p.OwnerId == ownerId && p.Lifecycle == ProjectLifecycle.Active,
            cancellation);

    IQueryable<TranscriptRevision> Latest(Guid projectId) =>
        db.TranscriptRevisions.Include(r => r.Lines).Where(r => r.ProjectId == projectId).OrderByDescending(r => r.Number);
}
