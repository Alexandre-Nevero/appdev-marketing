using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RoughCut.Web.Controllers;

// Public landing page. The only anonymous page besides /demo, the sign-in form and static assets;
// it shows the sample deck and the two ways in, and nothing about the owner's projects.
[AllowAnonymous]
public sealed class LandingController : Controller
{
    [HttpGet("/")]
    public IActionResult Index() => View("~/Views/Landing/Index.cshtml");
}
