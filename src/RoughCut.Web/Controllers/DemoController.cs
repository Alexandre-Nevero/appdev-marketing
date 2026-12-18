using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using RoughCut.Web.Hosting;
using RoughCut.Web.Models;
using RoughCut.Web.Models.Forms;

namespace RoughCut.Web.Controllers;

// Public sample workflow over the same sample data as /preview/*, reachable without sign-in
// in every environment. No project, source, plan or export record is read or written.
[AllowAnonymous]
[WithoutDatabase]
public sealed class DemoController : Controller
{
    const string SourceView = "~/Views/Review/Source.cshtml";
    const string PlanView = "~/Views/Review/Plan.cshtml";
    const string ExportView = "~/Views/Export/Index.cshtml";
    const string Note = "Sample project. Review, approval and download use the sample recording, not your video.";

    [HttpGet("/demo")]
    public IActionResult Index() => Screen("~/Views/Demo/Index.cshtml", Sample(PreviewSamples.Plan(Request.Query, null)));

    [HttpGet("/demo/source")]
    public IActionResult Source(string? state) => Screen(SourceView, Sample(PreviewSamples.Plan(Request.Query, state)));

    [HttpGet("/demo/plan")]
    public IActionResult Plan(string? state) => Screen(PlanView, Sample(PreviewSamples.Plan(Request.Query, state)));

    [HttpPost("/demo/plan")]
    [ValidateAntiForgeryToken]
    public IActionResult Approve([FromForm(Name = "")] SampleApprovalForm form)
    {
        var state = Request.Query["state"].ToString();
        var plan = Sample(PreviewSamples.Plan(Request.Query, state.Length > 0 ? state : null));
        if (!ModelState.IsValid || plan.Pending != 0 || plan.Kept.Count == 0 ||
            plan.State is "conflict" or "no-kept" || plan.Suggestions.Any(s =>
                s is { Flag: not null, Decision: Decision.Removed } && !form.Acknowledged.Contains(s.Number)))
        {
            ViewData["ApprovalError"] = "Keep or review remaining suggestions before approving.";
            return Screen(PlanView, plan);
        }

        return Redirect(QueryHelpers.AddQueryString(plan.PlanHref, "state", "approved"));
    }

    [HttpGet("/demo/export")]
    public IActionResult Export(string? state)
    {
        var screen = PreviewSamples.Export(Request.Query, state ?? "ready");
        return Screen(ExportView, screen with { Plan = Sample(screen.Plan) });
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
