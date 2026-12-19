using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Data;
using RoughCut.Web.Models;

namespace RoughCut.Web.Jobs;

// F-007 for the owner: submit, cancel and list jobs. The background worker runs them (JobRunner).
public sealed class JobQueue(ApplicationDbContext db)
{
    public const int MaxQueuedPerOwner = 5;   // FRD Q:jobs

    const string NotYours = "Sign in or open a project you own.";                // ERR-004
    const string QueueFull = "Processing queue is full. Wait or cancel a job.";  // ERR-007

    // `stillCurrent` says whether a finished job's result is still the current one. A finished job for the same input
    // is returned only then: after A, B, A the third request runs again instead of returning A's replaced result.
    public async Task<SubmitResult> SubmitAsync(string ownerId, Guid projectId, JobType type, string requestKey,
        CancellationToken cancellation = default, Func<JobRecord, Task<bool>>? stillCurrent = null)
    {
        // One write transaction (one writer at a time, WriteLock) from the first check to the save: two submits cannot both
        // count four waiting jobs and both add a fifth and sixth (FRD Q:jobs).
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellation) : null;
        var requiredState = type == JobType.Normalize ? SourceState.Preparing : SourceState.Ready;
        var owned = await db.Projects.AnyAsync(
            p => p.Id == projectId && p.OwnerId == ownerId && p.State == requiredState
                 && p.Lifecycle == ProjectLifecycle.Active, cancellation);
        if (!owned) return new(null, NotYours);

        // FRD §4: the same input again returns the job that is running, or the one already done while its result counts.
        var active = await Active(projectId, type, requestKey).FirstOrDefaultAsync(cancellation);
        if (active is not null) return new(active, null);
        var done = await Done(projectId, type, requestKey).FirstOrDefaultAsync(cancellation);
        if (done is not null && (stillCurrent is null || await stillCurrent(done))) return new(done, null);

        var waiting = await db.Jobs.CountAsync(j => j.OwnerId == ownerId && j.State == JobState.Queued, cancellation);
        if (waiting >= MaxQueuedPerOwner) return new(null, QueueFull);

        var job = new JobRecord { ProjectId = projectId, OwnerId = ownerId, Type = type, RequestKey = requestKey };
        db.Jobs.Add(job);
        try
        {
            if (!await db.SaveIfActiveAsync(projectId, cancellation)) return new(null, NotYours);   // deleted meanwhile
            if (transaction is not null) await transaction.CommitAsync(cancellation);
            return new(job, null);
        }
        catch (DbUpdateException)
        {
            // Two submits raced; the unique index let only one in. Return that one.
            db.ChangeTracker.Clear();
            var winner = await Active(projectId, type, requestKey).FirstOrDefaultAsync(cancellation);
            return winner is not null ? new(winner, null) : throw new InvalidOperationException("Job could not be saved.");
        }
    }

    // Returns null when the job does not exist or is not the owner's (ERR-004 without revealing which).
    public async Task<JobRecord?> CancelAsync(string ownerId, Guid jobId, CancellationToken cancellation = default)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            db.ChangeTracker.Clear();
            var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == jobId && j.OwnerId == ownerId, cancellation);
            if (job is null) return null;

            switch (job.State)
            {
                case JobState.Queued:
                    (job.State, job.FinishedAtUtc) = (JobState.Cancelled, DateTime.UtcNow);
                    break;
                case JobState.Running:
                    job.State = JobState.CancelRequested;   // saved first; the worker stops the tool next
                    break;
                default:
                    return job;                             // already stopping or finished: repeat cancel is harmless
            }

            try
            {
                await db.SaveChangesAsync(cancellation);
                return job;
            }
            catch (DbUpdateConcurrencyException)
            {
                // The worker changed the job at the same moment (for example it just started it). Look again.
            }
        }
        throw new InvalidOperationException("The job kept changing; try again.");
    }

    // Cancel from a project's screen: the job must also belong to that project, which must be the owner's and Active.
    // Another project's job is not found either (ERR-004).
    public async Task<JobRecord?> CancelInProjectAsync(string ownerId, Guid projectId, Guid jobId,
        CancellationToken cancellation = default)
    {
        var inProject = await db.Jobs.AsNoTracking()
            .Join(db.Projects.AsNoTracking(), j => j.ProjectId, p => p.Id, (j, p) => new { j, p })
            .AnyAsync(x => x.j.Id == jobId && x.j.ProjectId == projectId && x.j.OwnerId == ownerId
                           && x.p.OwnerId == ownerId && x.p.Lifecycle == ProjectLifecycle.Active, cancellation);
        return inProject ? await CancelAsync(ownerId, jobId, cancellation) : null;
    }

    // Rows for the frontend's Jobs/export screen (Models.Job), newest first, owner only.
    public async Task<IReadOnlyList<Job>> ForProjectAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var jobs = await db.Jobs.AsNoTracking()
            .Where(j => j.ProjectId == projectId && j.OwnerId == ownerId)
            .OrderByDescending(j => j.CreatedAtUtc)
            .ToListAsync(cancellation);

        return [.. jobs.Select(j => new Job(
            Name(j.Type),
            j.State,
            j.Error ?? j.Stage ?? "",
            new DateTimeOffset(DateTime.SpecifyKind(j.FinishedAtUtc ?? j.StartedAtUtc ?? j.CreatedAtUtc, DateTimeKind.Utc))))];
    }

    static string Name(JobType type) => type switch
    {
        JobType.Normalize => "Preparing video",
        JobType.Transcribe => "Transcription",
        JobType.Analyze => "Suggestions",
        JobType.Render => "Render",
        _ => type.ToString(),
    };

    // At most one per input (the unique index); a newer finished job for the same input comes first.
    IQueryable<JobRecord> Active(Guid projectId, JobType type, string requestKey) =>
        db.Jobs.Where(j => j.ProjectId == projectId && j.Type == type && j.RequestKey == requestKey
            && (j.State == JobState.Queued || j.State == JobState.Running || j.State == JobState.CancelRequested));

    IQueryable<JobRecord> Done(Guid projectId, JobType type, string requestKey) =>
        db.Jobs.Where(j => j.ProjectId == projectId && j.Type == type && j.RequestKey == requestKey
            && j.State == JobState.Succeeded).OrderByDescending(j => j.FinishedAtUtc).ThenByDescending(j => j.CreatedAtUtc);
}
