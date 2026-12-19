using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// F-001 Projects page: the signed-in owner's projects and the real import. Owner only (FRD §5.3).
[Authorize]
public class ProjectsController(ProjectList projects, ImportService import, UserManager<IdentityUser> users,
    ProjectDeletion deletion, RoughCut.Web.Jobs.ProgressService progress) : Controller
{
    const long FormBytes = 1_073_741_824 + 1_048_576;   // FRD Q:input 1 GiB file, plus room for the other fields

    string Owner => users.GetUserId(User)!;

    [HttpGet("/Projects")]
    public async Task<IActionResult> Index(CancellationToken cancellation) =>
        View(new ProjectsViewModel
        {
            Projects = await ListAsync(cancellation),
            UnfinishedDeletions = await deletion.UnfinishedAsync(Owner, cancellation),
        });

    // The dedicated upload page: one recording, its title and the consent, nothing else.
    [HttpGet("/Projects/New")]
    public IActionResult New() => View(new ProjectsViewModel { Uploading = true });

    // A project's own address: the processing screen until its first analysis is done, then the editor.
    [HttpGet("/Projects/{id:guid}")]
    public async Task<IActionResult> Open(Guid id, CancellationToken cancellation)
    {
        var status = await progress.ForProjectAsync(Owner, id, cancellation);
        if (status is null) return NotFound();
        if (status.Ready) return Redirect($"/Projects/{id}/Review");
        return View("Processing", status);
    }

    // What the processing screen and the dashboard poll. state changes when a stage moves on (the page then reloads).
    [HttpGet("/Projects/{id:guid}/Status")]
    public async Task<IActionResult> Status(Guid id, CancellationToken cancellation)
    {
        var status = await progress.ForProjectAsync(Owner, id, cancellation);
        if (status is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return Json(new
        {
            state = string.Join(',', status.Steps.Select(s => $"{s.Key}:{s.State}")) + (status.Ready ? ":ready" : ""),
            done = status.Ready || status.Error is not null,
            ready = status.Ready,
            steps = status.Steps.Select(s => new { s.Key, s.Label, state = s.State.ToString().ToLowerInvariant(), s.Detail, s.Fraction }),
            error = status.Error,
        });
    }

    // The dashboard's projects, each with where it is between upload and review.
    async Task<IReadOnlyList<ProjectSummary>> ListAsync(CancellationToken cancellation)
    {
        var list = await projects.ForOwnerAsync(Owner, cancellation);
        var states = await progress.ForProjectsAsync(Owner, [.. list.Select(p => p.Id)], cancellation);
        return [.. list.Select(p => p with { Progress = states.GetValueOrDefault(p.Id) })];
    }

    [HttpPost("/Projects/Import")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(FormBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FormBytes)]
    public async Task<IActionResult> Import(string? title, bool consent, IFormFile? recording, CancellationToken cancellation)
    {
        IReadOnlyList<ImportError> errors;
        if (recording is not { Length: > 0 })
        {
            errors = [.. ImportService.CheckForm(title, consent), new("Recording", "Choose an MP4 recording.")];
        }
        else
        {
            await using var upload = recording.OpenReadStream();
            var result = await import.ImportAsync(Owner, title, consent, recording.FileName, upload, cancellation);
            // Ready or Rejected: the project's own page shows its processing, or why it cannot be used.
            if (result.ProjectId is { } created) return Redirect($"/Projects/{created}");
            errors = result.Errors;
        }

        foreach (var error in errors) ModelState.AddModelError(error.Field, error.Message);
        if (errors.Any(e => e.Field != ""))
            ModelState.AddModelError("", "Check the highlighted fields or time ranges.");   // ERR-001

        // The upload page again, with the typed title kept and each refused field marked.
        return View(nameof(New), new ProjectsViewModel { Uploading = true, Title = title, Consent = consent });
    }

    [HttpPost("/Projects/{id:guid}/RetryNormalize")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryNormalize(Guid id, CancellationToken cancellation)
    {
        var error = await import.RetryNormalizeAsync(Owner, id, cancellation);
        if (error == "Sign in or open a project you own.") return NotFound();
        return Redirect($"/Projects/{id}");
    }

    [HttpPost("/Projects/{id:guid}/Rename")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Rename(Guid id, string? title, CancellationToken cancellation)
    {
        var name = title?.Trim() ?? "";
        if (name.Length == 0) return BadRequest("Enter a title.");
        if (name.Length > ProjectList.MaxTitleLength) name = name[..ProjectList.MaxTitleLength].TrimEnd();
        if (!await projects.RenameAsync(Owner, id, name, cancellation)) return NotFound();   // ERR-004
        return Redirect("/Projects");
    }

    // A second project from the same original, analysed afresh; opens on its processing page.
    [HttpPost("/Projects/{id:guid}/Duplicate")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Duplicate(Guid id, CancellationToken cancellation)
    {
        var title = (await projects.ForOwnerAsync(Owner, cancellation)).FirstOrDefault(p => p.Id == id)?.Title;
        if (title is null) return NotFound();
        var result = await import.DuplicateAsync(Owner, id, await projects.CopyTitleAsync(Owner, title, cancellation), cancellation);
        if (result.ProjectId is { } created) return Redirect($"/Projects/{created}");
        if (result.Errors.Any(e => e.Message == "Sign in or open a project you own.")) return NotFound();
        return Problem(result.Errors.FirstOrDefault()?.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    // F-008: deliberate, confirmed, antiforgery-checked. Deleting again retries an unfinished cleanup.
    [HttpPost("/Projects/{id:guid}/Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, bool confirm, CancellationToken cancellation)
    {
        if (!confirm) return BadRequest("Confirm that you want to delete this project.");
        var result = await deletion.DeleteAsync(Owner, id, cancellation);
        if (result.State is null) return NotFound();                           // ERR-004, nothing disclosed
        if (result.State == ProjectLifecycle.CleanupFailed)
        {
            // ERR-010: a real page that shows the exact message and the "Retry cleanup" form, with 409.
            Response.StatusCode = StatusCodes.Status409Conflict;
            return View(nameof(Index), new ProjectsViewModel
            {
                Projects = await ListAsync(cancellation),
                UnfinishedDeletions = await deletion.UnfinishedAsync(Owner, cancellation),
            });
        }
        return Redirect("/Projects");
    }
}
