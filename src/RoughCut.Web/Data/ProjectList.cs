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

        return [.. rows.Select(r => Summary(r.project, r.source))];
    }

    static ProjectSummary Summary(Project project, Source source) => new(
        project.Title,
        project.State,
        new DateTimeOffset(DateTime.SpecifyKind(project.CreatedAtUtc, DateTimeKind.Utc)),
        Media: project.State == SourceState.Ready
            ? new MediaFacts(TimeSpan.FromMilliseconds(source.DurationMs), source.VideoCodec!, source.AudioCodec!,
                source.FramesPerSecond, source.Width, source.Height)
            : null,
        RejectionReason: source.Rejection);
}
