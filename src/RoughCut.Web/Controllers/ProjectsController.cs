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
    ProjectDeletion deletion, RoughCut.Web.Jobs.ProgressService progress) : Controller
{
    const long FormBytes = 1_073_741_824 + 1_048_576;   // FRD Q:input 1 GiB file, plus room for the other fields

    string Owner => users.GetUserId(User)!;

    [HttpGet("/Projects")]
    public async Task<IActionResult> Index(string? sort, string? dir, CancellationToken cancellation)
    {
        var order = ProjectOrder.Parse(sort, dir);
        return View(new ProjectsViewModel
        {
            Projects = ProjectSort.Apply(await ListAsync(cancellation), order),
            Order = order,
            UnfinishedDeletions = await deletion.UnfinishedAsync(Owner, cancellation),
        });
    }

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
            // Ready or Rejected: the project's own page shows its processing, or why it cannot be used.
            if (result.ProjectId is { } created) return RedirectToAction(nameof(Open), new { id = created });
            foreach (var error in result.Errors) ModelState.AddModelError(error.Field, error.Message);
        }

        if (ModelState.Any(entry => entry.Key != "" && entry.Value is { Errors.Count: > 0 }))
            ModelState.AddModelError("", "Check the highlighted fields or time ranges.");   // ERR-001

        // The upload page again, with the typed title kept and each refused field marked.
        return View(nameof(New), new ProjectsViewModel { Uploading = true, Title = form.Title, Consent = form.Consent });
    }

    [HttpPost("/Projects/{id:guid}/RetryNormalize")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryNormalize(Guid id, CancellationToken cancellation)
    {
        var error = await import.RetryNormalizeAsync(Owner, id, cancellation);
        if (error == "Sign in or open a project you own.") return NotFound();
        return RedirectToAction(nameof(Open), new { id });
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

    // A second project from the same original, analysed afresh; opens on its processing page.
    [HttpPost("/Projects/{id:guid}/Duplicate")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Duplicate(Guid id, CancellationToken cancellation)
    {
        var title = (await projects.ForOwnerAsync(Owner, cancellation)).FirstOrDefault(p => p.Id == id)?.Title;
        if (title is null) return NotFound();
        var result = await import.DuplicateAsync(Owner, id, await projects.CopyTitleAsync(Owner, title, cancellation), cancellation);
        if (result.ProjectId is { } created) return RedirectToAction(nameof(Open), new { id = created });
        if (result.Errors.Any(e => e.Message == "Sign in or open a project you own.")) return NotFound();
        return Problem(result.Errors.FirstOrDefault()?.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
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
                Projects = await ListAsync(cancellation),
                UnfinishedDeletions = await deletion.UnfinishedAsync(Owner, cancellation),
            });
        }
        return RedirectToAction(nameof(Index));
    }
}
