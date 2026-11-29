using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

public class ProjectsController(IWebHostEnvironment env, DemoImports demo) : Controller
{
    // Backend seam: replace with the owner's projects, and add the streamed [HttpPost] Import action
    // that the form posts Title, Consent and Recording to. Until then, Development lists the sample rows
    // that DemoImportController records.
    public IActionResult Index()
    {
        IReadOnlyList<ProjectSummary> projects = env.IsDevelopment() ? demo.All : [];
        ViewData["Sample"] = projects.Count > 0;
        if (env.IsDevelopment()) ViewData["DemoImportedTitle"] = TempData["DemoImportedTitle"];
        return View(new ProjectsViewModel { Projects = projects });
    }
}
