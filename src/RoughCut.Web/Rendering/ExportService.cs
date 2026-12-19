using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Rendering;

public enum ExportFileKind { Video, Package }

// Current is false once a later edit or approval superseded the snapshot this export was made from. Folder is the
// export's private folder, never a public address. Height: the frame height it was made at (null: the source size).
public sealed record ExportView(Guid Id, Guid JobId, int PlanRevision, long OutputMs, DateTime CreatedAtUtc, bool Current,
    string Folder, int? Height = null);

public sealed record ExportFileResult(string? Path, string? DownloadName, string? ContentType, string? Error);

// F-006 for the owner: ask for a render of the current approval, list exports, download a current one.
public sealed class ExportService(ApplicationDbContext db, JobQueue queue, PlanService plans)
{
    public const string VideoName = "rough-cut.mp4";
    public const string PackageName = "rough-cut-package.zip";

    const string NotYours = "Sign in or open a project you own.";                                   // ERR-004
    const string Changed = "This project changed. Review the current version.";                     // ERR-005
    const string DidNotFinish = "Processing did not finish. No new completed export is available."; // ERR-009
    const string CheckFields = "Check the highlighted fields or time ranges.";                      // ERR-001

    // Output sizes offered besides the source size: frame heights, used only when smaller than the source.
    public static readonly int[] Heights = [1080, 720];

    // null height: the source size (the original key, so earlier renders still match).
    public static string RequestKey(string digest, int? height = null) =>
        height is { } h ? $"render:{digest}:{h}" : $"render:{digest}";

    // The digest and height a render key names; null when it is not a render key.
    public static (string Digest, int? Height)? ParseKey(string key)
    {
        if (!key.StartsWith("render:", StringComparison.Ordinal)) return null;
        var parts = key["render:".Length..].Split(':');
        return parts switch
        {
            [var digest] => (digest, null),
            [var digest, var h] when int.TryParse(h, out var height) && Heights.Contains(height) => (digest, height),
            _ => null,
        };
    }

    // The sizes this source can be exported at: its own, and each offered height below it.
    public static IReadOnlyList<int?> SizesFor(int sourceHeight) =>
        [null, .. Heights.Where(h => h < sourceHeight).Select(h => (int?)h)];

    // Only the current, valid approval can be rendered. The same approval again returns the same job.
    public async Task<SubmitResult> RequestAsync(string ownerId, Guid projectId, Guid approvalId,
        CancellationToken cancellation = default, int? height = null)
    {
        if (!await Owns(ownerId, projectId, cancellation)) return new(null, NotYours);
        var sourceHeight = await db.Sources.Where(s => s.ProjectId == projectId).Select(s => s.Height).SingleAsync(cancellation);
        if (!SizesFor(sourceHeight).Contains(height)) return new(null, CheckFields);   // refused, never clamped
        var approval = await plans.ApprovedSnapshotAsync(projectId, cancellation);
        if (approval is null || approval.Id != approvalId) return new(null, Changed);

        var done = await db.Exports.AsNoTracking().Where(e => e.ApprovalId == approvalId && e.Height == height)
            .Join(db.Jobs.AsNoTracking(), e => e.JobId, j => j.Id, (_, job) => job).FirstOrDefaultAsync(cancellation);
        if (done is not null) return new(done, null);

        // A finished render of the same digest counts only if it was published for this approval: an export of an
        // earlier, revoked approval is never offered again (F-006), so render again.
        return await queue.SubmitAsync(ownerId, projectId, JobType.Render, RequestKey(approval.Digest, height), cancellation,
            stillCurrent: done => db.Exports.AnyAsync(e => e.JobId == done.Id && e.ApprovalId == approvalId, cancellation));
    }

    public async Task<IReadOnlyList<ExportView>> ListAsync(string ownerId, Guid projectId, CancellationToken cancellation = default)
    {
        if (!await Owns(ownerId, projectId, cancellation)) return [];
        var current = (await plans.ApprovedSnapshotAsync(projectId, cancellation))?.Id;
        var exports = await db.Exports.AsNoTracking().Where(e => e.ProjectId == projectId).ToListAsync(cancellation);
        return [.. exports.OrderByDescending(e => e.CreatedAtUtc)
            .Select(e => new ExportView(e.Id, e.JobId, e.PlanRevision, e.OutputMs, e.CreatedAtUtc, e.ApprovalId == current,
                e.Folder, e.Height))];
    }

    // The newest render of the plan's current approval: the one the Download screen describes. Without a current approval
    // there is none; an older approval's render is history. Any size counts: "render:{digest}" or "render:{digest}:{height}".
    public async Task<JobRecord?> LatestRenderAsync(string ownerId, Guid projectId, PlanView plan,
        CancellationToken cancellation = default)
    {
        if (plan.Approval != ApprovalState.Approved) return null;
        var key = RequestKey(plan.Digest);
        return await db.Jobs.AsNoTracking()
            .Where(j => j.ProjectId == projectId && j.OwnerId == ownerId && j.Type == JobType.Render
                && (j.RequestKey == key || j.RequestKey.StartsWith(key + ":")))
            .OrderByDescending(j => j.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellation);
    }

    // A superseded export is history: it is listed, but not offered as a current download.
    public async Task<ExportFileResult> FileAsync(string ownerId, Guid exportId, ExportFileKind kind,
        CancellationToken cancellation = default)
    {
        var export = await (from e in db.Exports.AsNoTracking()
                            join p in db.Projects on e.ProjectId equals p.Id
                            where e.Id == exportId && p.OwnerId == ownerId && p.Lifecycle == ProjectLifecycle.Active
                            select e).SingleOrDefaultAsync(cancellation);
        if (export is null) return new(null, null, null, NotYours);
        if ((await plans.ApprovedSnapshotAsync(export.ProjectId, cancellation))?.Id != export.ApprovalId)
            return new(null, null, null, Changed);

        var (name, type) = kind == ExportFileKind.Video ? (VideoName, "video/mp4") : (PackageName, "application/zip");
        var path = Path.Combine(export.Folder, name);
        return File.Exists(path) ? new(path, name, type, null) : new(null, null, null, DidNotFinish);
    }

    // Only an owned, Ready, Active project can be rendered: a Rejected or deleting project is a plain 404.
    Task<bool> Owns(string ownerId, Guid projectId, CancellationToken cancellation) =>
        db.Projects.AnyAsync(p => p.Id == projectId && p.OwnerId == ownerId && p.State == SourceState.Ready
            && p.Lifecycle == ProjectLifecycle.Active, cancellation);
}
