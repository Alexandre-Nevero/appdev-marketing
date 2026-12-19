using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RoughCut.Web.Data;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Analysis;

public sealed record TakeView(Guid Id, PlanRange Range);
public sealed record SectionView(Guid Id, IReadOnlyList<TakeView> Takes, bool FromProposal = false);
public sealed record SectionResult(Guid? SectionId, string? Error);

// What the current transcript revision proposes as retakes (RetakeProposer). Confirmable: the latest analysis used this
// revision, so a confirmed group's suggestion joins that run; otherwise the owner runs Find suggestions first.
public sealed record ProposalList(int? TranscriptRevision, IReadOnlyList<RetakeProposer.Proposal> Proposals, bool Confirmable)
{
    public static readonly ProposalList None = new(null, [], false);
}

// F-003: the owner confirms which source ranges are takes of the same passage, by hand or from a transcript proposal.
// Only confirmed takes are compared for repeats; grouping takes carries no claim that they say the same thing. Every
// grouping change is a new plan revision and revokes approval (PlanService.RegroupAsync).
public sealed class SectionService(ApplicationDbContext db)
{
    const string CheckFields = "Check the highlighted fields or time ranges.";   // ERR-001
    const string NotYours = "Sign in or open a project you own.";                // ERR-004
    const string Changed = "This project changed. Review the current version.";  // ERR-005

    // At least two takes, positive, in bounds, in source order, not overlapping each other or another section.
    public async Task<SectionResult> ConfirmAsync(string ownerId, Guid projectId, IReadOnlyList<PlanRange> takes,
        CancellationToken cancellation = default)
    {
        var durationMs = await DurationAsync(ownerId, projectId, cancellation);
        if (durationMs is null) return new(null, NotYours);
        if (takes.Count < 2 || !RenderPlan.IsValid(durationMs.Value, takes)) return new(null, CheckFields);

        // The write lock (WriteLock) before the overlap check: two overlapping sections confirmed at once cannot both pass it.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        return await SaveAsync(transaction, projectId, takes, alongside: null, cancellation);
    }

    // The proposals of the current transcript revision, leaving out any that touch a confirmed section.
    public async Task<ProposalList> ProposalsAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        if (await DurationAsync(ownerId, projectId, cancellation) is null) return ProposalList.None;
        var (revision, _, proposals) = await ProposeAsync(projectId, cancellation);
        if (revision is null) return ProposalList.None;
        var run = await LatestRunAsync(projectId, cancellation);
        return new(revision, proposals, run?.TranscriptRevision == revision);
    }

    // One click on a proposal: its takes become a section exactly as proposed. The proposal is worked out again, under
    // the write lock, from the transcript revision the page showed. A page older than the transcript, the sections or
    // the analysis is refused (ERR-005). The section and its repeat suggestions commit together; the suggestions join
    // the latest analysis run, pending (BR-001). Nothing is analysed again and no other suggestion changes.
    public async Task<SectionResult> ConfirmProposalAsync(string ownerId, Guid projectId, int transcriptRevision, string key,
        CancellationToken cancellation = default)
    {
        var durationMs = await DurationAsync(ownerId, projectId, cancellation);
        if (durationMs is null) return new(null, NotYours);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var (revision, lines, proposals) = await ProposeAsync(projectId, cancellation);
        var proposal = revision == transcriptRevision ? proposals.FirstOrDefault(p => p.Key == key) : null;
        var run = await LatestRunAsync(projectId, cancellation);
        if (proposal is null || run is null || run.TranscriptRevision != revision) return new(null, Changed);

        var takes = proposal.Takes.Select(t => new PlanRange(t.StartMs, t.EndMs)).ToList();
        if (!RenderPlan.IsValid(durationMs.Value, takes)) return new(null, CheckFields);
        return await SaveAsync(transaction, projectId, takes, alongside: section =>
        {
            section.FromProposal = true;
            foreach (var candidate in Repeats.ForSection(projectId, section, lines))
            {
                candidate.RunId = run.Id;
                db.Candidates.Add(candidate);
            }
        }, cancellation);
    }

    // The automatic first pass (AutoPipeline): every current transcript proposal becomes a section, as proposed, before
    // the first analysis compares their takes. Grouping is not a cut: each comparison is still a pending suggestion the
    // owner decides (BR-001), and "Keep both" declines it. Returns how many sections were added.
    public async Task<int> ConfirmAllProposalsAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        var durationMs = await DurationAsync(ownerId, projectId, cancellation);
        if (durationMs is null) return 0;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var (revision, _, proposals) = await ProposeAsync(projectId, cancellation);
        if (revision is null || proposals.Count == 0) return 0;

        var taken = new List<PlanRange>();
        var added = 0;
        foreach (var proposal in proposals)
        {
            var takes = proposal.Takes.Select(t => new PlanRange(t.StartMs, t.EndMs)).ToList();
            if (!RenderPlan.IsValid(durationMs.Value, takes)
                || takes.Any(t => taken.Any(o => t.StartMs < o.EndMs && o.StartMs < t.EndMs))) continue;
            taken.AddRange(takes);
            db.Sections.Add(new TakeSection
            {
                ProjectId = projectId,
                FromProposal = true,
                Takes = [.. takes.Select((t, index) => new ConfirmedTake { Index = index, StartMs = t.StartMs, EndMs = t.EndMs })],
            });
            added++;
        }
        if (added == 0) return 0;
        await PlanService.RegroupAsync(db, projectId, [], cancellation);
        if (!await db.SaveIfActiveAsync(projectId, cancellation)) return 0;
        await transaction.CommitAsync(cancellation);
        return added;
    }

    public async Task<IReadOnlyList<SectionView>> ListAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        if (await DurationAsync(ownerId, projectId, cancellation) is null) return [];
        var sections = await db.Sections.AsNoTracking().Include(s => s.Takes)
            .Where(s => s.ProjectId == projectId).ToListAsync(cancellation);
        return [.. sections.OrderBy(s => s.Takes.Min(t => t.StartMs)).Select(s => new SectionView(s.Id,
            [.. s.Takes.OrderBy(t => t.Index).Select(t => new TakeView(t.Id, new PlanRange(t.StartMs, t.EndMs)))], s.FromProposal))];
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

    // Saves a new section of these takes as the next plan revision, in the caller's write transaction (begun before its
    // checks), and commits it. alongside adds whatever must commit with the section.
    async Task<SectionResult> SaveAsync(IDbContextTransaction transaction, Guid projectId, IReadOnlyList<PlanRange> takes,
        Action<TakeSection>? alongside, CancellationToken cancellation)
    {
        var others = await db.Sections.AsNoTracking().Where(s => s.ProjectId == projectId)
            .SelectMany(s => s.Takes).Select(t => new PlanRange(t.StartMs, t.EndMs)).ToListAsync(cancellation);
        if (takes.Any(t => others.Any(o => t.StartMs < o.EndMs && o.StartMs < t.EndMs))) return new(null, CheckFields);

        var section = new TakeSection
        {
            ProjectId = projectId,
            Takes = [.. takes.Select((t, index) => new ConfirmedTake { Index = index, StartMs = t.StartMs, EndMs = t.EndMs })],
        };
        alongside?.Invoke(section);
        db.Sections.Add(section);
        await PlanService.RegroupAsync(db, projectId, [], cancellation);   // a plan change: approval is revoked (F-005)
        if (!await db.SaveIfActiveAsync(projectId, cancellation)) return new(null, NotYours);
        await transaction.CommitAsync(cancellation);
        return new(section.Id, null);
    }

    // The current transcript revision, its usable lines and what they propose. Words already inside a confirmed section
    // are never proposed again.
    async Task<(int? Revision, IReadOnlyList<TranscriptLine> Lines, IReadOnlyList<RetakeProposer.Proposal> Proposals)>
        ProposeAsync(Guid projectId, CancellationToken cancellation)
    {
        var revision = await db.TranscriptRevisions.AsNoTracking().Include(r => r.Lines)
            .Where(r => r.ProjectId == projectId).OrderByDescending(r => r.Number).FirstOrDefaultAsync(cancellation);
        if (revision is null) return (null, [], []);
        var lines = revision.Lines.Where(l => l.Available).OrderBy(l => l.Index).ToList();
        var confirmed = await db.Sections.AsNoTracking().Where(s => s.ProjectId == projectId)
            .SelectMany(s => s.Takes).Select(t => new { t.StartMs, t.EndMs }).ToListAsync(cancellation);
        var proposals = RetakeProposer.Propose(
            lines.Select(l => new RetakeProposer.Line(l.Index, l.Available, WordTimes.Parse(l.Words))),
            [.. confirmed.Select(t => (t.StartMs, t.EndMs))]);
        return (revision.Number, lines, proposals);
    }

    Task<AnalysisRun?> LatestRunAsync(Guid projectId, CancellationToken cancellation) =>
        db.AnalysisRuns.AsNoTracking().Where(r => r.ProjectId == projectId).OrderByDescending(r => r.Number)
            .FirstOrDefaultAsync(cancellation);

    Task<long?> DurationAsync(string ownerId, Guid projectId, CancellationToken cancellation) =>
        (from project in db.Projects
         join source in db.Sources on project.Id equals source.ProjectId
         where project.Id == projectId && project.OwnerId == ownerId && project.State == SourceState.Ready
               && project.Lifecycle == ProjectLifecycle.Active
         select (long?)source.DurationMs).SingleOrDefaultAsync(cancellation);
}
