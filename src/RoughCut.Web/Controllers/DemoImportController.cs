using System.Collections.Concurrent;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// Development-only stand-in for the backend's streamed import. It checks the form, records a sample row
// and discards the file. Delete this file and its registration in Program.cs when the real import lands.
public class DemoImportController(IWebHostEnvironment env, DemoImports imports) : Controller
{
    const long MaxBytes = 1L << 30;                  // FRD Q:input: 1 GiB
    const long FormBytes = MaxBytes + (1L << 20);    // room for the form fields around the file

    [HttpPost("/Projects/Import")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(FormBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FormBytes)]
    public IActionResult Import(string? title, bool consent, IFormFile? recording)
    {
        if (!env.IsDevelopment()) return NotFound();

        if (string.IsNullOrWhiteSpace(title)) ModelState.AddModelError("Title", "Enter a title.");
        if (!consent) ModelState.AddModelError("Consent", "Confirm you have permission to process this recording.");
        if (recording is not { Length: > 0 }) ModelState.AddModelError("Recording", "Choose an MP4 recording.");
        else if (!recording.FileName.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            ModelState.AddModelError("Recording", "This recording is outside the supported format. It is not an MP4 file.");
        else if (recording.Length > MaxBytes)
            ModelState.AddModelError("Recording", "This recording is outside the supported format. It is larger than 1 GiB.");

        if (!ModelState.IsValid)
        {
            ModelState.AddModelError("", "Check the highlighted fields or time ranges.");
            ViewData["Sample"] = imports.All.Count > 0;
            return View("~/Views/Projects/Index.cshtml", new ProjectsViewModel { Projects = imports.All, Title = title, Consent = consent });
        }

        // The file is not stored or probed, so the row has no media facts. Review opens the sample source review.
        var importedTitle = title!.Trim();
        imports.Add(new ProjectSummary(importedTitle, SourceState.Ready, DateTimeOffset.Now, ReviewUrl: "/preview/source?fresh=true"));
        TempData["DemoImportedTitle"] = importedTitle;
        return Redirect("/");
    }
}

// Sample rows added by DemoImportController, newest first. Lost when the app restarts.
public sealed class DemoImports
{
    readonly ConcurrentStack<ProjectSummary> items = new();

    public IReadOnlyList<ProjectSummary> All => [.. items];

    public void Add(ProjectSummary project) => items.Push(project);
}
