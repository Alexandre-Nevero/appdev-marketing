using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Data;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Analysis;

public sealed record TakeView(Guid Id, PlanRange Range);
public sealed record SectionView(Guid Id, IReadOnlyList<TakeView> Takes);
public sealed record SectionResult(Guid? SectionId, string? Error);

// F-003: the owner confirms which source ranges are takes of the same passage. Only confirmed takes are
// compared for repeats; grouping takes carries no claim that they say the same thing. Every grouping change is a
// new plan revision and revokes approval (PlanService.RegroupAsync).
public sealed class SectionService(RoughCutDb db)
{
    const string CheckFields = "Check the highlighted fields or time ranges.";   // ERR-001
    const string NotYours = "Sign in or open a project you own.";                // ERR-004

    // At least two takes, positive, in bounds, in source order, not overlapping each other or another section.
    public async Task<SectionResult> ConfirmAsync(string ownerId, Guid projectId, IReadOnlyList<PlanRange> takes,
        CancellationToken cancellation = default)
    {
        var durationMs = await DurationAsync(ownerId, projectId, cancellation);
        if (durationMs is null) return new(null, NotYours);
        if (takes.Count < 2 || !RenderPlan.IsValid(durationMs.Value, takes)) return new(null, CheckFields);

        // The write lock (WriteLock) before the overlap check: two overlapping sections confirmed at once cannot both pass it.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var others = await db.Sections.AsNoTracking().Where(s => s.ProjectId == projectId)
            .SelectMany(s => s.Takes).Select(t => new PlanRange(t.StartMs, t.EndMs)).ToListAsync(cancellation);
        if (takes.Any(t => others.Any(o => t.StartMs < o.EndMs && o.StartMs < t.EndMs))) return new(null, CheckFields);

        var section = new TakeSection
        {
            ProjectId = projectId,
            Takes = [.. takes.Select((t, index) => new ConfirmedTake { Index = index, StartMs = t.StartMs, EndMs = t.EndMs })],
        };
        db.Sections.Add(section);
        await PlanService.RegroupAsync(db, projectId, [], cancellation);   // a plan change: approval is revoked (F-005)
        if (!await db.SaveIfActiveAsync(projectId, cancellation)) return new(null, NotYours);
        await transaction.CommitAsync(cancellation);
        return new(section.Id, null);
    }

    public async Task<IReadOnlyList<SectionView>> ListAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        if (await DurationAsync(ownerId, projectId, cancellation) is null) return [];
        var sections = await db.Sections.AsNoTracking().Include(s => s.Takes)
            .Where(s => s.ProjectId == projectId).ToListAsync(cancellation);
        return [.. sections.OrderBy(s => s.Takes.Min(t => t.StartMs)).Select(s => new SectionView(s.Id,
            [.. s.Takes.OrderBy(t => t.Index).Select(t => new TakeView(t.Id, new PlanRange(t.StartMs, t.EndMs)))]))];
    }

    // Repeat suggestions that compared its takes are superseded in the same save (their decisions stop applying).
    public async Task<string?> RemoveAsync(string ownerId, Guid projectId, Guid sectionId, CancellationToken cancellation = default)
    {
        if (await DurationAsync(ownerId, projectId, cancellation) is null) return NotYours;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var section = await db.Sections.Include(s => s.Takes)
            .SingleOrDefaultAsync(s => s.Id == sectionId && s.ProjectId == projectId, cancellation);
        if (section is null) return NotYours;

        var takeIds = section.Takes.Select(t => (Guid?)t.Id).ToList();
        var affected = await db.Candidates
            .Where(c => c.ProjectId == projectId && !c.Superseded
                        && (takeIds.Contains(c.EarlierTakeId) || takeIds.Contains(c.LaterTakeId)))
            .Select(c => c.Id).ToListAsync(cancellation);
        await PlanService.RegroupAsync(db, projectId, affected, cancellation);
        db.Sections.Remove(section);
        if (!await db.SaveIfActiveAsync(projectId, cancellation)) return NotYours;
        await transaction.CommitAsync(cancellation);
        return null;
    }

    Task<long?> DurationAsync(string ownerId, Guid projectId, CancellationToken cancellation) =>
        (from project in db.Projects
         join source in db.Sources on project.Id equals source.ProjectId
         where project.Id == projectId && project.OwnerId == ownerId && project.State == SourceState.Ready
               && project.Lifecycle == ProjectLifecycle.Active
         select (long?)source.DurationMs).SingleOrDefaultAsync(cancellation);
}
