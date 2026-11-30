using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// F-001 Projects page: the signed-in owner's projects and the real import. Owner only (FRD §5.3).
[Authorize]
public class ProjectsController(ProjectList projects, ImportService import, UserManager<IdentityUser> users) : Controller
{
    const long FormBytes = 1_073_741_824 + 1_048_576;   // FRD Q:input 1 GiB file, plus room for the other fields

    string Owner => users.GetUserId(User)!;

    public async Task<IActionResult> Index(CancellationToken cancellation) =>
        View(new ProjectsViewModel { Projects = await projects.ForOwnerAsync(Owner, cancellation) });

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
            if (result.ProjectId is not null) return Redirect("/");   // Ready or Rejected: the new row explains which
            errors = result.Errors;
        }

        foreach (var error in errors) ModelState.AddModelError(error.Field, error.Message);
        if (errors.Any(e => e.Field != ""))
            ModelState.AddModelError("", "Check the highlighted fields or time ranges.");   // ERR-001

        var model = new ProjectsViewModel
        {
            Projects = await projects.ForOwnerAsync(Owner, cancellation),
            Title = title,
            Consent = consent,
        };
        return View(nameof(Index), model);
    }
}
