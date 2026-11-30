using Microsoft.AspNetCore.Mvc;

namespace RoughCut.Web.Controllers;

// Development-only design sandbox with labeled sample data.
public class SandboxController(IWebHostEnvironment env) : Controller
{
    static readonly string[] Directions = ["d1", "d2", "d3", "d4"];
    static readonly string[] Screens = ["first", "review", "approve"];

    [HttpGet("/_design-sandbox")]
    public IActionResult Index() => env.IsDevelopment() ? View("~/Views/Sandbox/Index.cshtml") : NotFound();

    [HttpGet("/_design-sandbox/{direction}/{screen}")]
    public IActionResult Screen(string direction, string screen)
    {
        if (!env.IsDevelopment() || !Directions.Contains(direction) || !Screens.Contains(screen)) return NotFound();

        ViewData["Direction"] = direction;
        ViewData["Screen"] = screen;
        return View($"~/Views/Sandbox/{direction}/{screen}.cshtml");
    }
}
