using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Media;

namespace RoughCut.Web.Controllers;

// PRD §6.1/§6.3 Setup: the real tool checks for the signed-in owner, never sample data.
[Authorize]
public sealed class SetupController(SetupCheck setup) : Controller
{
    [HttpGet("/Setup")]
    public async Task<IActionResult> Index(CancellationToken cancellation)
    {
        var ownerName = User.Identity?.Name;
        return View("~/Views/Setup/Index.cshtml", await setup.CheckAsync(ownerName, cancellation));
    }
}
