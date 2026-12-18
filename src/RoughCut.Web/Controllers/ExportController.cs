using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Controllers;

// F-006/F-007 live Download screen for the signed-in owner: the real export, its job, and its downloads.
// Every unowned, missing, non-Ready or deleting project is a plain 404 (ERR-004).
[Authorize]
public sealed class ExportController(RoughCutDb db, UserManager<IdentityUser> users, PlanService plans,
    TranscriptService transcripts, SectionService sections, ExportService exports, JobQueue jobs) : Controller
{
    const string NotYours = "Sign in or open a project you own.";   // ERR-004

    string Owner => users.GetUserId(User)!;

    [HttpGet("/Projects/{id:guid}/Export")]
    public async Task<IActionResult> Index(Guid id, CancellationToken cancellation)
    {
        var owner = Owner;
        var plan = await plans.CurrentAsync(owner, id, cancellation);
        if (plan is null) return NotFound();

        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.OwnerId == owner
            && p.State == SourceState.Ready && p.Lifecycle == ProjectLifecycle.Active, cancellation);
        if (project is null) return NotFound();
        var source = await db.Sources.AsNoTracking().SingleOrDefaultAsync(s => s.ProjectId == id, cancellation);
        if (source is null) return NotFound();
        var transcript = await transcripts.CurrentAsync(owner, id, cancellation);
        if (transcript is null) return NotFound();
        var sectionList = await sections.ListAsync(owner, id, cancellation);

        DateTime? approvedAt = plan.ApprovalId is { } approvalId
            ? await db.Approvals.AsNoTracking().Where(a => a.Id == approvalId)
                .Select(a => (DateTime?)a.ApprovedAtUtc).SingleOrDefaultAsync(cancellation)
            : null;

        var screen = ReviewScreenBuilder.Build(project, source, plan, transcript, sectionList, approvedAt);

        var exportList = await exports.ListAsync(owner, id, cancellation);
        var jobList = await jobs.ForProjectAsync(owner, id, cancellation);
        // Only the current approval's render describes this page's state: an older approval's job is history.
        var latestRender = plan.Approval == ApprovalState.Approved
            ? await db.Jobs.AsNoTracking()
                .Where(j => j.ProjectId == id && j.OwnerId == owner && j.Type == JobType.Render
                    && (j.RequestKey == ExportService.RequestKey(plan.Digest)
                        || j.RequestKey.StartsWith(ExportService.RequestKey(plan.Digest) + ":")))
                .OrderByDescending(j => j.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellation)
            : null;

        var currentExport = exportList.FirstOrDefault(e => e.Current);
        var activeJob = latestRender is { State: JobState.Queued or JobState.Running or JobState.CancelRequested }
            ? latestRender : null;
        var state = plan.Approval == ApprovalState.Revoked && exportList.Count > 0 ? "stale" : null;
        // A render in progress (another size, say) is shown before an export already made.
        var renderState = activeJob?.State
            ?? (currentExport is not null ? JobState.Succeeded : latestRender?.State ?? JobState.Queued);

        IReadOnlyList<ExportFile> files = [];
        string? videoUrl = null, packageUrl = null;
        if (currentExport is not null)
        {
            var folder = await db.Exports.AsNoTracking().Where(e => e.Id == currentExport.Id)
                .Select(e => e.Folder).SingleAsync(cancellation);
            videoUrl = $"/Exports/{currentExport.Id}/video";
            packageUrl = $"/Exports/{currentExport.Id}/package";
            files =
            [
                new(ExportService.VideoName, "video", FileSize(Path.Combine(folder, ExportService.VideoName)),
                    $"MP4, {Timeline.Format((int)currentExport.OutputMs)}."),
                new(ExportService.PackageName, "package", FileSize(Path.Combine(folder, ExportService.PackageName)),
                    "Includes manifest.json, transcript.json when available, and summary.txt."),
            ];
        }

        return View("~/Views/Export/Index.cshtml", new ExportScreen
        {
            Plan = screen,
            Render = renderState,
            ProcessedMs = (int)Math.Clamp(latestRender?.ProcessedMs ?? 0, 0, int.MaxValue),
            Stage = latestRender?.Stage,
            State = state,
            Files = files,
            Jobs = jobList,
            ProjectId = id,
            ApprovalId = plan.ApprovalId,
            ActiveJobId = activeJob?.Id,
            VideoDownloadUrl = videoUrl,
            PackageDownloadUrl = packageUrl,
            Error = TempData["ExportError"] as string,
            SourceWidth = source.Width,
            SourceHeight = source.Height,
            Sizes = ExportService.SizesFor(source.Height),
            Height = activeJob is not null ? ExportService.ParseKey(activeJob.RequestKey)?.Height : currentExport?.Height,
            Started = latestRender is not null || currentExport is not null,
        });
    }

    // What the export page polls while a render runs: the page reloads when the state word changes, and moves its
    // progress bar from processedMs in between.
    [HttpGet("/Projects/{id:guid}/Export/Status")]
    public async Task<IActionResult> Status(Guid id, CancellationToken cancellation)
    {
        var owner = Owner;
        var plan = await plans.CurrentAsync(owner, id, cancellation);
        if (plan is null) return NotFound();
        var key = plan.Approval == ApprovalState.Approved ? ExportService.RequestKey(plan.Digest) : null;
        var job = key is null ? null : await db.Jobs.AsNoTracking()
            .Where(j => j.ProjectId == id && j.OwnerId == owner && j.Type == JobType.Render
                && (j.RequestKey == key || j.RequestKey.StartsWith(key + ":")))
            .OrderByDescending(j => j.CreatedAtUtc)
            .Select(j => new { j.State, j.ProcessedMs, j.Stage })
            .FirstOrDefaultAsync(cancellation);
        var state = job is null ? "none" : job.State == JobState.CancelRequested ? "cancel_requested" : job.State.ToString().ToLowerInvariant();
        return Json(new
        {
            state,
            done = job is null || job.State is not (JobState.Queued or JobState.Running or JobState.CancelRequested),
            processedMs = job?.ProcessedMs ?? 0,
            stage = job?.Stage,
        });
    }

    // Export from the final-cut page: pressing Export approves exactly the cut the page showed (the plan revision and
    // snapshot digest must both still be current), then asks for a render at the chosen size. Nothing undecided is
    // approved: open suggestions must be kept or decided first.
    [HttpPost("/Projects/{id:guid}/Export/Start")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(Guid id, [Microsoft.AspNetCore.Mvc.ModelBinding.BindRequired] int expectedRevision,
        string? digest, int? height, CancellationToken cancellation)
    {
        var back = $"/Projects/{id}/Export";
        if (!ModelState.IsValid)
        {
            TempData["ExportError"] = "Check the highlighted fields or time ranges.";
            return Redirect(back);
        }
        var approval = await plans.ApproveAsync(Owner, id, expectedRevision, digest ?? "", reviewed: true, cancellation);
        if (approval.Error == NotYours) return NotFound();
        if (approval.Error is not null || approval.ApprovalId is not { } approvalId)
        {
            TempData["ExportError"] = approval.Error;
            return Redirect(back);
        }
        var result = await exports.RequestAsync(Owner, id, approvalId, cancellation, height);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ExportError"] = result.Error;
        return Redirect(back);
    }

    [HttpPost("/Projects/{id:guid}/Export/Render")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Render(Guid id, Guid approvalId, int? height, CancellationToken cancellation)
    {
        var result = await exports.RequestAsync(Owner, id, approvalId, cancellation, height);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ExportError"] = result.Error;
        return Redirect($"/Projects/{id}/Export");
    }

    [HttpPost("/Projects/{id:guid}/Jobs/{jobId:guid}/Cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, Guid jobId, CancellationToken cancellation)
    {
        var owner = Owner;
        // The job must belong to this Active project and owner; another project's job is a plain 404.
        var matches = await db.Jobs.AsNoTracking()
            .Join(db.Projects.AsNoTracking(), j => j.ProjectId, p => p.Id, (j, p) => new { j, p })
            .AnyAsync(x => x.j.Id == jobId && x.j.ProjectId == id && x.j.OwnerId == owner
                           && x.p.OwnerId == owner && x.p.Lifecycle == ProjectLifecycle.Active, cancellation);
        if (!matches) return NotFound();
        if (await jobs.CancelAsync(owner, jobId, cancellation) is null) return NotFound();
        return Redirect($"/Projects/{id}/Export");
    }

    static string FileSize(string path) =>
        System.IO.File.Exists(path) ? $"{new FileInfo(path).Length / 1024:N0} KB" : "Ready";
}
