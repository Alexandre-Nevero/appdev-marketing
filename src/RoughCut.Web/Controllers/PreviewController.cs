using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// Development-only design preview: renders real views with labeled sample data until the backend exists.
public class PreviewController(IWebHostEnvironment env) : Controller
{
    const string ProjectsView = "~/Views/Projects/Index.cshtml";

    static readonly ProjectSummary[] SampleProjects =
    [
        new("Lesson 4 - Recursion explained", SourceState.Ready, new(2026, 11, 21, 14, 5, 0, TimeSpan.Zero),
            new MediaFacts(TimeSpan.FromSeconds(402), "H.264", "AAC", 30, 1920, 1080), ReviewUrl: "/_design-sandbox/d4/review"),
        new("Channel intro retake", SourceState.Validating, new(2026, 11, 22, 9, 12, 0, TimeSpan.Zero)),
        new("Q&A answers, batch 2", SourceState.Rejected, new(2026, 11, 20, 17, 40, 0, TimeSpan.Zero),
            RejectionReason: "Variable frame rate detected. The supported format needs a constant 30 fps."),
        new("Product walkthrough", SourceState.Uploading, new(2026, 11, 22, 10, 2, 0, TimeSpan.Zero)),
        new("Office hours: every question about async/await, cancellation tokens and why my demo froze halfway",
            SourceState.Ready, new(2026, 11, 18, 11, 30, 0, TimeSpan.Zero),
            new MediaFacts(TimeSpan.FromSeconds(587), "H.264", "AAC", 30, 1280, 720), ReviewUrl: "/_design-sandbox/d4/review"),
    ];

    // PROTOTYPE (throwaway): sample decisions for the layout variants. Delete with Views/Projects/Prototype/.
    static readonly Dictionary<string, PrototypeDecision[]> SampleDecisions = new()
    {
        [SampleProjects[0].Title] =
        [
            new(1, "Repeated take", 58.0, 5.2, "removed", "Take 1 of 2"),
            new(2, "Quiet section", 91.0, 4.1, "pending", "4.7 s below −40 dBFS"),
            new(3, "Repeated take", 167.0, 5.4, "pending", "Take 1 of 2"),
            new(4, "Quiet section", 276.0, 4.9, "kept", "5.4 s below −40 dBFS"),
        ],
        [SampleProjects[4].Title] =
        [
            new(1, "Repeated take", 40.0, 6.0, "removed", "Take 1 of 2"),
            new(2, "Quiet section", 122.0, 3.5, "kept", "4.1 s below −40 dBFS"),
            new(3, "Quiet section", 205.0, 8.0, "removed", "8.6 s below −40 dBFS"),
            new(4, "Repeated take", 318.0, 4.2, "removed", "Take 2 of 3"),
            new(5, "Quiet section", 402.0, 5.0, "kept", "5.6 s below −40 dBFS"),
            new(6, "Repeated take", 511.0, 7.1, "removed", "Take 1 of 2"),
        ],
    };

    [HttpGet("/preview/projects")]
    public IActionResult Projects(string? state, string? variant, int rows = 5, int p = 0)
    {
        if (!env.IsDevelopment()) return NotFound();

        ViewData["Sample"] = true;
        var key = variant?.ToUpperInvariant();
        if (ProjectsPrototype.Variants.Any(v => v.Key == key))
        {
            var shown = SampleProjects.Take(Math.Clamp(rows, 1, SampleProjects.Length)).ToArray();
            return View($"~/Views/Projects/Prototype/Variant{key}.cshtml",
                new ProjectsPrototype(shown, SampleDecisions, key!, Math.Clamp(p, 0, shown.Length - 1), SampleProjects.Length));
        }
        switch (state)
        {
            case "empty":
                return View(ProjectsView, new ProjectsViewModel());
            case "errors":
                ModelState.AddModelError("Consent", "Confirm you have permission to process this recording.");
                ModelState.AddModelError("Recording", "This recording is outside the supported format. Variable frame rate detected.");
                ModelState.AddModelError("", "Storage is unavailable. Your original has not been replaced.");
                return View(ProjectsView, new ProjectsViewModel { Projects = SampleProjects, Title = "Lesson 5 - Binary search" });
            default:
                return View(ProjectsView, new ProjectsViewModel { Projects = SampleProjects });
        }
    }
}
