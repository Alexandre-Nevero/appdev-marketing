using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;
using RoughCut.Web.Screens;
using RoughCut.Web.Models.Forms;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Controllers;

// F-006/F-007 live Download screen for the signed-in owner: the real export, its job, and its downloads.
// Every unowned, missing, non-Ready or deleting project is a plain 404 (ERR-004).
[Authorize]
public sealed class ExportController(ProjectReviews reviews, PlanService plans, ExportService exports, JobQueue jobs,
    UserManager<IdentityUser> users) : Controller
{
    const string NotYours = "Sign in or open a project you own.";              // ERR-004
    const string CheckFields = "Check the highlighted fields or time ranges."; // ERR-001

    string Owner => users.GetUserId(User)!;

    [HttpGet("/Projects/{id:guid}/Export")]
    public async Task<IActionResult> Index(Guid id, CancellationToken cancellation)
    {
        var owner = Owner;
        var review = await reviews.LoadAsync(owner, id, cancellation);
        if (review is null) return NotFound();
        var plan = review.Plan;
        var screen = ReviewScreenBuilder.Build(review.Project, review.Source, plan, review.Transcript, review.Sections,
            review.ApprovedAtUtc);

        var exportList = await exports.ListAsync(owner, id, cancellation);
        var jobList = await jobs.ForProjectAsync(owner, id, cancellation);
        var latestRender = await exports.LatestRenderAsync(owner, id, plan, cancellation);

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
            videoUrl = $"/Exports/{currentExport.Id}/video";
            packageUrl = $"/Exports/{currentExport.Id}/package";
            files =
            [
                new(ExportService.VideoName, "video", FileSize(Path.Combine(currentExport.Folder, ExportService.VideoName)),
                    $"MP4, {Timeline.Format((int)currentExport.OutputMs)}."),
                new(ExportService.PackageName, "package", FileSize(Path.Combine(currentExport.Folder, ExportService.PackageName)),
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
            SourceWidth = review.Source.Width,
            SourceHeight = review.Source.Height,
            Sizes = ExportService.SizesFor(review.Source.Height),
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
        var job = await exports.LatestRenderAsync(owner, id, plan, cancellation);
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
    public async Task<IActionResult> Start([FromRoute] Guid id, ApprovalForm form, int? height, CancellationToken cancellation)
    {
        if (!ModelState.IsValid)
        {
            TempData["ExportError"] = CheckFields;
            return RedirectToAction(nameof(Index), new { id });
        }
        var approval = await plans.ApproveAsync(Owner, id, form.ExpectedRevision!.Value, form.Digest ?? "", reviewed: true,
            cancellation);
        if (approval.Error == NotYours) return NotFound();
        if (approval.Error is not null || approval.ApprovalId is not { } approvalId)
        {
            TempData["ExportError"] = approval.Error;
            return RedirectToAction(nameof(Index), new { id });
        }
        var result = await exports.RequestAsync(Owner, id, approvalId, cancellation, height);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ExportError"] = result.Error;
        return RedirectToAction(nameof(Index), new { id });
    }

    [HttpPost("/Projects/{id:guid}/Export/Render")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Render([FromRoute] Guid id, RenderForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid)
        {
            TempData["ExportError"] = CheckFields;
            return RedirectToAction(nameof(Index), new { id });
        }
        var result = await exports.RequestAsync(Owner, id, form.ApprovalId!.Value, cancellation, form.Height);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ExportError"] = result.Error;
        return RedirectToAction(nameof(Index), new { id });
    }

    // The job must belong to this owner's Active project; another project's job is a plain 404.
    [HttpPost("/Projects/{id:guid}/Jobs/{jobId:guid}/Cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel([FromRoute] Guid id, [FromRoute] Guid jobId, CancellationToken cancellation)
    {
        if (await jobs.CancelInProjectAsync(Owner, id, jobId, cancellation) is null) return NotFound();
        return RedirectToAction(nameof(Index), new { id });
    }

    static string FileSize(string path) =>
        System.IO.File.Exists(path) ? $"{new FileInfo(path).Length / 1024:N0} KB" : "Ready";
}
