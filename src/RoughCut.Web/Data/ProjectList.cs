using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Models;

namespace RoughCut.Web.Data;

// The owner's projects, newest first, as the rows the Projects page shows (Models.ProjectSummary).
// Only the given owner's projects are ever returned (FRD §5.3 ownership checks).
public sealed class ProjectList(RoughCutDb db)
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

        return [.. rows.Select(r => Summary(r.project, r.source,
            pending.TryGetValue(r.project.Id, out var count) ? count : null))];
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
                .Where(d => revisionIds.Contains(d.RevisionId))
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

    static ProjectSummary Summary(Project project, Source source, int? pending) => new(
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
        Id: project.Id);
}
