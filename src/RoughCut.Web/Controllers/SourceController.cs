using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Data;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// FRD F-001, §5.3: the original recording plays only for its signed-in owner, with seeking (HTTP ranges).
// Files are never served from wwwroot. Anything the owner may not see is a plain 404 (ERR-004).
[Authorize]
public sealed class SourceController(RoughCutDb db, UserManager<IdentityUser> users,
    Microsoft.Extensions.Options.IOptions<RoughCut.Web.Media.LocalToolsOptions> tools) : Controller
{
    [HttpGet("/Projects/{id:guid}/source")]
    public async Task<IActionResult> Original(Guid id, CancellationToken cancellation)
    {
        var owner = users.GetUserId(User);
        var path = await (
            from project in db.Projects
            where project.Id == id && project.OwnerId == owner && project.State == SourceState.Ready
                  && project.Lifecycle == ProjectLifecycle.Active
            join source in db.Sources on project.Id equals source.ProjectId
            select source.StoredPath
        ).FirstOrDefaultAsync(cancellation);

        if (path is null || !System.IO.File.Exists(path)) return NotFound();

        Response.Headers.CacheControl = "no-store";         // private media stays out of browser caches
        Response.Headers.XContentTypeOptions = "nosniff";    // the browser must treat it as video, nothing else
        return PhysicalFile(path, "video/mp4", enableRangeProcessing: true);
    }

    // The editor's waveform, as base64 bytes (Media/Peaks). 204 when FFmpeg is unavailable: the timeline still works.
    [HttpGet("/Projects/{id:guid}/peaks")]
    public async Task<IActionResult> Waveform(Guid id, CancellationToken cancellation)
    {
        var owner = users.GetUserId(User);
        var path = await (
            from project in db.Projects
            where project.Id == id && project.OwnerId == owner && project.State == SourceState.Ready
                  && project.Lifecycle == ProjectLifecycle.Active
            join source in db.Sources on project.Id equals source.ProjectId
            select source.StoredPath
        ).FirstOrDefaultAsync(cancellation);
        if (path is null || !System.IO.File.Exists(path)) return NotFound();

        var peaks = await RoughCut.Web.Media.Peaks.ForAsync(tools.Value.FfmpegPath, path, cancellation);
        if (peaks is null) return NoContent();
        Response.Headers.CacheControl = "private, no-store";
        return Json(new { perSecond = RoughCut.Web.Media.Peaks.PerSecond, peaks = Convert.ToBase64String(peaks) });
    }
}
