using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Models;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Plans;

// Everything the Review Source, Plan and Download screens read about one project.
public sealed record ProjectReview(Project Project, Source Source, PlanView Plan, TranscriptView Transcript,
    IReadOnlyList<SectionView> Sections, DateTime? ApprovedAtUtc);

// F-002 to F-006: the owner's project as the review screens see it. Only an owned, Ready, Active project is found;
// every other one, missing included, is null, so a screen never reveals whether it exists (ERR-004).
public sealed class ProjectReviews(ApplicationDbContext db, PlanService plans, TranscriptService transcripts, SectionService sections)
{
    public async Task<ProjectReview?> LoadAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var plan = await plans.CurrentAsync(ownerId, projectId, cancellation);
        if (plan is null) return null;

        var project = await Reviewable(ownerId, projectId).AsNoTracking().SingleOrDefaultAsync(cancellation);
        if (project is null) return null;
        var source = await db.Sources.AsNoTracking().SingleOrDefaultAsync(s => s.ProjectId == projectId, cancellation);
        if (source is null) return null;

        var transcript = await transcripts.CurrentAsync(ownerId, projectId, cancellation);
        if (transcript is null) return null;
        var sectionList = await sections.ListAsync(ownerId, projectId, cancellation);

        DateTime? approvedAt = plan.ApprovalId is { } approvalId
            ? await db.Approvals.AsNoTracking().Where(a => a.Id == approvalId)
                .Select(a => (DateTime?)a.ApprovedAtUtc).SingleOrDefaultAsync(cancellation)
            : null;
        return new(project, source, plan, transcript, sectionList, approvedAt);
    }

    // F-001, FRD §5.3: the file the review screens play as the recording, or null when the owner may not see it.
    public Task<string?> PlaybackPathAsync(string ownerId, Guid projectId, CancellationToken cancellation = default) =>
        (from project in Reviewable(ownerId, projectId)
         join source in db.Sources on project.Id equals source.ProjectId
         select source.StoredPath).FirstOrDefaultAsync(cancellation);

    IQueryable<Project> Reviewable(string ownerId, Guid projectId) =>
        db.Projects.Where(p => p.Id == projectId && p.OwnerId == ownerId && p.State == SourceState.Ready
            && p.Lifecycle == ProjectLifecycle.Active);
}
