using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Controllers;

// FRD F-001, §5.3: the original recording plays only for its signed-in owner, with seeking (HTTP ranges).
// Files are never served from wwwroot. Anything the owner may not see is a plain 404 (ERR-004).
[Authorize]
public sealed class SourceController(ProjectReviews reviews, UserManager<IdentityUser> users) : Controller
{
    [HttpGet("/Projects/{id:guid}/source")]
    public async Task<IActionResult> Original(Guid id, CancellationToken cancellation)
    {
        var path = await reviews.PlaybackPathAsync(users.GetUserId(User)!, id, cancellation);
        if (path is null || !System.IO.File.Exists(path)) return NotFound();

        Response.Headers.CacheControl = "no-store";         // private media stays out of browser caches
        Response.Headers.XContentTypeOptions = "nosniff";    // the browser must treat it as video, nothing else
        return PhysicalFile(path, "video/mp4", enableRangeProcessing: true);
    }
}
