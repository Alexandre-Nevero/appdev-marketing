using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Hosting;

namespace RoughCut.Web.Controllers;

// Public landing page and its privacy page. The only anonymous pages besides /demo, the sign-in form and static assets;
// they show the sample deck, the two ways in and how Cutlist handles a video, and nothing about the owner's projects.
[AllowAnonymous]
[WithoutDatabase]
public sealed class LandingController : Controller
{
    [HttpGet("/")]
    public IActionResult Index() => View("~/Views/Landing/Index.cshtml");

    [HttpGet("/privacy")]
    public IActionResult Privacy() => View("~/Views/Landing/Privacy.cshtml");
}
