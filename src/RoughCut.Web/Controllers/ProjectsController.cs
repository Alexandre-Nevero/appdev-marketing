using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Models.Forms;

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
    public async Task<IActionResult> Import(ImportViewModel form, CancellationToken cancellation)
    {
        // ImportViewModel's annotations have checked the fields. [Required] lets a named but empty file through;
        // that is no recording either.
        if (form.Recording is { Length: 0 }) ModelState.AddModelError(nameof(form.Recording), ImportService.RecordingRequired);

        if (ModelState.IsValid)
        {
            // The service checks the form again, then the file itself: byte cap, probe and tested list.
            await using var upload = form.Recording!.OpenReadStream();
            var result = await import.ImportAsync(Owner, form.Title, form.Consent, form.Recording.FileName, upload, cancellation);
            if (result.ProjectId is not null) return RedirectToAction(nameof(Index));   // Ready or Rejected: the new row explains which
            foreach (var error in result.Errors) ModelState.AddModelError(error.Field, error.Message);
        }

        if (ModelState.Any(entry => entry.Key != "" && entry.Value is { Errors.Count: > 0 }))
            ModelState.AddModelError("", "Check the highlighted fields or time ranges.");   // ERR-001

        var model = new ProjectsViewModel
        {
            Projects = await projects.ForOwnerAsync(Owner, cancellation),
            UnfinishedDeletions = await deletion.UnfinishedAsync(Owner, cancellation),
            Title = form.Title,
            Consent = form.Consent,
        };
        return View(nameof(Index), model);
    }

    [HttpPost("/Projects/{id:guid}/RetryNormalize")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryNormalize(Guid id, CancellationToken cancellation)
    {
        var error = await import.RetryNormalizeAsync(Owner, id, cancellation);
        if (error == "Sign in or open a project you own.") return NotFound();
        return RedirectToAction(nameof(Index));
    }

    // F-001 rename. Another owner's, missing or deleting project is a plain 404 (ERR-004).
    [HttpGet("/Projects/{id:guid}/Edit")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellation) =>
        await projects.TitleAsync(Owner, id, cancellation) is { } title
            ? View(new EditProjectViewModel { Id = id, CurrentTitle = title, Title = title })
            : NotFound();

    // Post, then redirect to the list, then get: a saved rename never re-posts on refresh.
    [HttpPost("/Projects/{id:guid}/Edit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromRoute] Guid id, EditProjectViewModel form, CancellationToken cancellation)
    {
        form.Id = id;   // the route names the project; a posted "id" field binds to nothing
        if (ModelState.IsValid)
        {
            var outcome = await projects.RenameAsync(Owner, id, form.Title!, cancellation);
            if (outcome == RenameOutcome.Renamed) return RedirectToAction(nameof(Index));
            if (outcome == RenameOutcome.Changed)
                ModelState.AddModelError("", "This project changed. Review the current version.");   // ERR-005
        }

        // ERR-001 or ERR-005: the form comes back with the typed title. A project that is not the owner's
        // Active project is a 404 whatever was typed.
        form.CurrentTitle = await projects.TitleAsync(Owner, id, cancellation);
        return form.CurrentTitle is null ? NotFound() : View(form);
    }

    // F-008: deliberate, confirmed, antiforgery-checked. Deleting again retries an unfinished cleanup.
    [HttpPost("/Projects/{id:guid}/Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromRoute] Guid id, [Bind(Prefix = "")] DeleteProjectForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return BadRequest(DeleteProjectForm.ConfirmRequired);   // confirm missing, false or unreadable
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
        return RedirectToAction(nameof(Index));
    }
}
