using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Data;

// The owner's projects, newest first, as the rows the Projects page shows (Models.ProjectSummary).
// Only the given owner's projects are ever returned (FRD §5.3 ownership checks).
public sealed class ProjectList(ApplicationDbContext db)
{
    public async Task<IReadOnlyList<ProjectSummary>> ForOwnerAsync(string ownerId, CancellationToken cancellation = default)
    {
        var rows = await (
            from project in db.Projects
            where project.OwnerId == ownerId && project.Lifecycle == ProjectLifecycle.Active   // F-008
            join source in db.Sources on project.Id equals source.ProjectId
            orderby project.CreatedAtUtc descending
            select new { project, source }
        ).ToListAsync(cancellation);

        var ready = rows.Where(r => r.project.State == SourceState.Ready).Select(r => r.project.Id).ToList();
        var pending = await PendingAsync(ready, cancellation);
        var preparingIds = rows.Where(r => r.project.State == SourceState.Preparing).Select(r => r.project.Id).ToList();
        var preparing = await PreparingAsync(preparingIds, rows.ToDictionary(r => r.project.Id, r => r.source.DurationMs), cancellation);

        return [.. rows.Select(r => Summary(r.project, r.source,
            pending.TryGetValue(r.project.Id, out var count) ? count : null,
            preparing.TryGetValue(r.project.Id, out var status) ? status : null))];
    }

    // The title of one of the owner's Active projects, or null: another owner's, missing or deleting project
    // reads the same as no project (ERR-004).
    public Task<string?> TitleAsync(string ownerId, Guid projectId, CancellationToken cancellation = default) =>
        db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId && p.OwnerId == ownerId && p.Lifecycle == ProjectLifecycle.Active)
            .Select(p => p.Title)
            .SingleOrDefaultAsync(cancellation);

    // Renames one of the owner's Active projects. The title is not part of the approval snapshot (FRD §6.2), so
    // renaming never revokes an approval (BR-004); a later render reads the new title for its edit summary.
    // The transaction takes the write lock before the read (WriteLock), so a deletion either finishes first
    // (NotFound) or waits until the rename is saved.
    public async Task<RenameOutcome> RenameAsync(string ownerId, Guid projectId, string title,
        CancellationToken cancellation = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var project = await db.Projects.SingleOrDefaultAsync(
            p => p.Id == projectId && p.OwnerId == ownerId && p.Lifecycle == ProjectLifecycle.Active, cancellation);
        if (project is null) return RenameOutcome.NotFound;

        project.Title = title.Trim();
        try
        {
            await db.SaveChangesAsync(cancellation);
            await transaction.CommitAsync(cancellation);
            return RenameOutcome.Renamed;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another write changed the project after it was read: nothing is saved, the owner tries again (ERR-005).
            db.ChangeTracker.Clear();
            return RenameOutcome.Changed;
        }
    }

    // "Artemis interview" → "Artemis interview (copy)", "… (copy 2)", … never longer than a title may be.
    public async Task<string> CopyTitleAsync(string ownerId, string title, CancellationToken cancellation = default)
    {
        const int max = RoughCut.Web.Media.ImportService.TitleMaxLength;
        var taken = (await db.Projects.AsNoTracking()
            .Where(p => p.OwnerId == ownerId && p.Lifecycle == ProjectLifecycle.Active)
            .Select(p => p.Title).ToListAsync(cancellation)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        title = System.Text.RegularExpressions.Regex.Replace(title, @"\s\(copy(?: \d+)?\)$", "");   // a copy of a copy is "(copy 2)"
        for (var n = 1; ; n++)
        {
            var suffix = n == 1 ? " (copy)" : $" (copy {n})";
            var name = title.Length + suffix.Length > max ? title[..(max - suffix.Length)].TrimEnd() + suffix : title + suffix;
            if (!taken.Contains(name)) return name;
        }
    }

    async Task<Dictionary<Guid, PreparingStatus>> PreparingAsync(
        IReadOnlyList<Guid> projectIds, Dictionary<Guid, long> durations, CancellationToken cancellation)
    {
        if (projectIds.Count == 0) return [];
        var jobs = await db.Jobs.AsNoTracking()
            .Where(j => projectIds.Contains(j.ProjectId) && j.Type == JobType.Normalize)
            .OrderByDescending(j => j.CreatedAtUtc)
            .ToListAsync(cancellation);

        var result = new Dictionary<Guid, PreparingStatus>();
        foreach (var group in jobs.GroupBy(j => j.ProjectId))
        {
            var latest = group.First();
            var durationMs = durations.GetValueOrDefault(group.Key);
            var canRetry = latest.State is JobState.Failed or JobState.Cancelled;
            result[group.Key] = new PreparingStatus(
                latest.State,
                latest.Stage ?? (latest.State == JobState.Queued ? "Waiting to prepare working copy" : "Preparing working copy"),
                latest.ProcessedMs,
                durationMs,
                latest.State == JobState.Failed ? latest.Error : latest.State == JobState.Cancelled ? "Preparation was cancelled." : null,
                canRetry);
        }
        return result;
    }

    // Pending suggestions per project: the non-superseded candidates the newest plan revision has not decided.
    // No active candidates means nothing to decide, so the project is absent from the map (Pending is null).
    async Task<Dictionary<Guid, int>> PendingAsync(IReadOnlyList<Guid> projectIds, CancellationToken cancellation)
    {
        if (projectIds.Count == 0) return [];

        var candidates = await db.Candidates.AsNoTracking()
            .Where(c => projectIds.Contains(c.ProjectId) && !c.Superseded)
            .Select(c => new { c.ProjectId, c.Id })
            .ToListAsync(cancellation);
        if (candidates.Count == 0) return [];

        // Only the newest plan revision counts; an older revision's decisions are history.
        var latest = await db.PlanRevisions.AsNoTracking()
            .Where(r => projectIds.Contains(r.ProjectId)
                && !db.PlanRevisions.Any(newer => newer.ProjectId == r.ProjectId && newer.Number > r.Number))
            .Select(r => new { r.Id, r.ProjectId })
            .ToListAsync(cancellation);

        var owners = latest.ToDictionary(r => r.Id, r => r.ProjectId);
        var decided = new Dictionary<Guid, HashSet<Guid>>();
        if (owners.Count > 0)
        {
            var revisionIds = owners.Keys.ToList();
            var decisions = await db.Set<PlanDecision>().AsNoTracking()
                .Where(d => revisionIds.Contains(d.RevisionId) && d.Choice != DecisionChoice.Later)   // later: still to decide
                .Select(d => ValueTuple.Create(d.RevisionId, d.CandidateId))
                .ToListAsync(cancellation);
            foreach (var (revisionId, candidateId) in decisions)
            {
                var projectId = owners[revisionId];
                (decided.TryGetValue(projectId, out var ids) ? ids : decided[projectId] = []).Add(candidateId);
            }
        }

        return candidates
            .GroupBy(c => c.ProjectId)
            .ToDictionary(
                g => g.Key,
                g => decided.TryGetValue(g.Key, out var ids) ? g.Count(c => !ids.Contains(c.Id)) : g.Count());
    }

    static ProjectSummary Summary(Project project, Source source, int? pending, PreparingStatus? preparing) => new(
        project.Title,
        project.State,
        new DateTimeOffset(DateTime.SpecifyKind(project.CreatedAtUtc, DateTimeKind.Utc)),
        Media: project.State == SourceState.Ready
            ? new MediaFacts(TimeSpan.FromMilliseconds(source.DurationMs), source.VideoCodec!, source.AudioCodec!,
                source.FramesPerSecond, source.Width, source.Height)
            : null,
        RejectionReason: source.Rejection,
        ReviewUrl: project.State == SourceState.Ready ? $"/Projects/{project.Id}/Review" : null,
        Pending: pending,
        Id: project.Id,
        Preparing: preparing);
}

// What a rename did: saved, refused because the project is not the owner's Active project (ERR-004), or refused
// because the project changed while it was being saved (ERR-005).
public enum RenameOutcome { Renamed, NotFound, Changed }
