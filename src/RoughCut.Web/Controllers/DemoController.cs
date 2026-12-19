using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using RoughCut.Web.Hosting;
using RoughCut.Web.Models;
using RoughCut.Web.Screens;
using RoughCut.Web.Models.Forms;

namespace RoughCut.Web.Controllers;

// Public sample workflow over the same sample data as /preview/*, reachable without sign-in
// in every environment. No project, source, plan or export record is read or written.
[AllowAnonymous]
[WithoutDatabase]
public sealed class DemoController : Controller
{
    const string SourceView = "~/Views/Review/Source.cshtml";
    const string ExportView = "~/Views/Export/Index.cshtml";
    const string Note = "Sample project. Your choices are not saved, and your own videos are never used.";

    // The sample opens straight in the editor.
    [HttpGet("/demo")]
    public IActionResult Index(string? state) => Screen(SourceView, Sample(PreviewSamples.Plan(Request.Query, state)));

    [HttpGet("/demo/source")]
    public IActionResult Source(string? state) => Screen(SourceView, Sample(PreviewSamples.Plan(Request.Query, state)));

    // The cut is checked and approved on the final-cut page.
    [HttpGet("/demo/plan")]
    public IActionResult Plan() => Redirect("/demo/export" + Request.QueryString);

    [HttpGet("/demo/export")]
    public IActionResult Export(string? state)
    {
        var screen = PreviewSamples.Export(Request.Query, state);
        return Screen(ExportView, screen with { Plan = Sample(screen.Plan) });
    }

    // The demo projects: real recordings with the suggestions Cutlist's pipeline found in them (DemoLibrary). The literal
    // routes above win over these, so /demo/source and /demo/export stay the sample's.
    [HttpGet("/demo/{slug}")]
    public IActionResult Project(string slug, [FromServices] DemoLibrary demos)
    {
        if (DemoLibrary.Find(slug) is not { } project || demos.Recording(project) is not { } recording) return NotFound();
        return DemoScreen(SourceView, DemoLibrary.Plan(project, recording, Request.Query));
    }

    [HttpGet("/demo/{slug}/export")]
    public IActionResult ProjectExport(string slug, [FromServices] DemoLibrary demos)
    {
        if (DemoLibrary.Find(slug) is not { } project || demos.Recording(project) is not { } recording) return NotFound();
        return DemoScreen(ExportView, DemoLibrary.Export(recording, DemoLibrary.Plan(project, recording, Request.Query)));
    }

    IActionResult DemoScreen(string view, object model)
    {
        ViewData["DemoProject"] = true;
        var result = Screen(view, model);
        ViewData["SampleNote"] = "Demo project. A real NASA recording with the suggestions Cutlist found in it. Your choices are not saved.";
        return result;
    }

    IActionResult Screen(string view, object model)
    {
        ViewData["Sample"] = true;
        ViewData["SampleNote"] = Note;
        ViewData["AddVideoHref"] = "/demo";
        ViewData["SampleSetupHref"] = "/Account/SignIn";
        return View(view, model);
    }

    // The sample keeps its decisions in the URL, so only the three screen links need rewriting.
    static ReviewScreen Sample(ReviewScreen plan) => plan with
    {
        SourceHref = Move(plan.SourceHref),
        PlanHref = Move(plan.PlanHref),
        ExportHref = Move(plan.ExportHref),
    };

    static string Move(string href) => href.StartsWith("/preview/", StringComparison.Ordinal)
        ? "/demo/" + href["/preview/".Length..]
        : href;
}
