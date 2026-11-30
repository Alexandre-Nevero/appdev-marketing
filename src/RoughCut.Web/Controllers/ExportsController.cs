using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Controllers;

// F-006 downloads: only the signed-in owner, only a current export, never from wwwroot (FRD §5.3).
// Anything the owner may not see is a plain 404 (ERR-004); a superseded export is 409 with ERR-005.
[Authorize]
public sealed class ExportsController(ExportService exports, UserManager<IdentityUser> users) : Controller
{
    [HttpGet("/Exports/{id:guid}/video")]
    public Task<IActionResult> Video(Guid id, CancellationToken cancellation) => Send(id, ExportFileKind.Video, cancellation);

    [HttpGet("/Exports/{id:guid}/package")]
    public Task<IActionResult> Package(Guid id, CancellationToken cancellation) => Send(id, ExportFileKind.Package, cancellation);

    async Task<IActionResult> Send(Guid id, ExportFileKind kind, CancellationToken cancellation)
    {
        var file = await exports.FileAsync(users.GetUserId(User)!, id, kind, cancellation);
        if (file.Path is null)
            return file.Error == "This project changed. Review the current version." ? Conflict(file.Error) : NotFound();

        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return PhysicalFile(file.Path, file.ContentType!, file.DownloadName, enableRangeProcessing: true);
    }
}
