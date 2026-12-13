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
    ProjectDeletion deletion) : Controller
{
    const long FormBytes = 1_073_741_824 + 1_048_576;   // FRD Q:input 1 GiB file, plus room for the other fields

    string Owner => users.GetUserId(User)!;

    [HttpGet("/Projects")]
    public async Task<IActionResult> Index(CancellationToken cancellation) =>
        View(new ProjectsViewModel
        {
            Projects = await projects.ForOwnerAsync(Owner, cancellation),
            UnfinishedDeletions = await deletion.UnfinishedAsync(Owner, cancellation),
        });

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
            if (result.ProjectId is not null) return Redirect("/Projects");   // Ready or Rejected: the new row explains which
            errors = result.Errors;
        }

        foreach (var error in errors) ModelState.AddModelError(error.Field, error.Message);
        if (errors.Any(e => e.Field != ""))
            ModelState.AddModelError("", "Check the highlighted fields or time ranges.");   // ERR-001

        var model = new ProjectsViewModel
        {
            Projects = await projects.ForOwnerAsync(Owner, cancellation),
            UnfinishedDeletions = await deletion.UnfinishedAsync(Owner, cancellation),
            Title = title,
            Consent = consent,
        };
        return View(nameof(Index), model);
    }

    [HttpPost("/Projects/{id:guid}/RetryNormalize")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryNormalize(Guid id, CancellationToken cancellation)
    {
        var error = await import.RetryNormalizeAsync(Owner, id, cancellation);
        if (error == "Sign in or open a project you own.") return NotFound();
        return Redirect("/Projects");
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
                Projects = await projects.ForOwnerAsync(Owner, cancellation),
                UnfinishedDeletions = await deletion.UnfinishedAsync(Owner, cancellation),
            });
        }
        return Redirect("/Projects");
    }
}
