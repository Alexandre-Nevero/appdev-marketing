using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Models;
using RoughCut.Web.Models.Forms;

namespace RoughCut.Web.Controllers;

// Development-only design preview: renders the real views with labeled sample data until the backend exists.
// Each screen takes ?state= for the non-happy states in PRD 6.1; decisions travel as ?d1=t2&d3=removed.
public class PreviewController(IWebHostEnvironment env) : Controller
{
    const string ProjectsView = "~/Views/Projects/Index.cshtml";

    [HttpGet("/preview/projects")]
    public IActionResult Projects(string? state)
    {
        if (!env.IsDevelopment()) return NotFound();

        ViewData["Sample"] = true;
        switch (state)
        {
            case "empty":
                return View(ProjectsView, new ProjectsViewModel());
            case "errors":
                ModelState.AddModelError("Consent", "Confirm you have permission to process this recording.");
                ModelState.AddModelError("Recording", "This recording is outside the supported format. Variable frame rate detected.");
                ModelState.AddModelError("", "Storage is unavailable. Your original has not been replaced.");
                return View(ProjectsView, new ProjectsViewModel { Projects = PreviewSamples.Projects, Title = "Lesson 5 - Binary search" });
            default:
                return View(ProjectsView, new ProjectsViewModel { Projects = PreviewSamples.Projects });
        }
    }

    [HttpGet("/preview/source")]
    public IActionResult Source(string? state) => Screen("~/Views/Review/Source.cshtml", PreviewSamples.Plan(Request.Query, state));

    [HttpGet("/preview/plan")]
    public IActionResult Plan(string? state) => Screen("~/Views/Review/Plan.cshtml", PreviewSamples.Plan(Request.Query, state));

    [HttpPost("/preview/plan")]
    [ValidateAntiForgeryToken]
    public IActionResult Approve([FromQuery] string? state, [FromForm(Name = "")] SampleApprovalForm form)
    {
        if (!env.IsDevelopment()) return NotFound();

        var plan = PreviewSamples.Plan(Request.Query, state);
        if (!ModelState.IsValid || plan.Pending != 0 || plan.Kept.Count == 0 ||
            plan.State is "conflict" or "no-kept" || plan.Suggestions.Any(s =>
                s is { Flag: not null, Decision: Decision.Removed } && !form.Acknowledged.Contains(s.Number)))
        {
            ViewData["ApprovalError"] = "Keep or review remaining suggestions before approving.";
            return Screen("~/Views/Review/Plan.cshtml", plan);
        }

        // Only the Development fixture is carried in the URL. The backend owns the stored approval.
        return Redirect(Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(
            plan.PlanHref, "state", "approved"));
    }

    [HttpGet("/preview/export")]
    public IActionResult Export(string? state) => Screen("~/Views/Export/Index.cshtml", PreviewSamples.Export(Request.Query, state));

    [HttpGet("/preview/setup")]
    public IActionResult Setup(string? state) => Screen("~/Views/Setup/Index.cshtml", PreviewSamples.Setup(state));

    IActionResult Screen(string view, object model)
    {
        if (!env.IsDevelopment()) return NotFound();

        ViewData["Sample"] = true;
        return View(view, model);
    }
}
