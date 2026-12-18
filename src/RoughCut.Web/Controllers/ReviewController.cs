using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Analysis;
using RoughCut.Web.Models;
using RoughCut.Web.Models.Forms;
using RoughCut.Web.Plans;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Controllers;

// F-002/F-003/F-004/F-005 live review screens for the signed-in owner. Every unowned, missing, non-Ready or
// deleting project is a plain 404 (ERR-004), so the screens never reveal whether it exists.
[Authorize]
public sealed class ReviewController(ProjectReviews reviews, PlanService plans, TranscriptService transcripts,
    SectionService sections, AnalysisService analysis, UserManager<IdentityUser> users) : Controller
{
    const string NotYours = "Sign in or open a project you own.";              // ERR-004
    const string CheckFields = "Check the highlighted fields or time ranges."; // ERR-001

    string Owner => users.GetUserId(User)!;

    // Post, then redirect, then get: each edit lands back on the screen it came from.
    RedirectToActionResult ToSource(Guid id) => RedirectToAction(nameof(Source), new { id });
    RedirectToActionResult ToPlan(Guid id) => RedirectToAction(nameof(Plan), new { id });

    // A form its annotations refuse (a field missing, unreadable or out of range) never reaches a service: "abc" as a
    // start time must not become 0 (ERR-001). The services check their own rules again; background jobs call them too.
    IActionResult Refused(string errorKey, IActionResult back)
    {
        TempData[errorKey] = CheckFields;
        return back;
    }

    // edit: a proposal key, whose takes "Edit before confirming" puts in the manual section form. at: show the
    // suggestion that starts at this source millisecond first (the one a proposal confirmation just made).
    [HttpGet("/Projects/{id:guid}/Review")]
    public async Task<IActionResult> Source(Guid id, string? edit, int? at, CancellationToken cancellation)
    {
        var screen = await ScreenAsync(id, cancellation, proposals: true, edit, at);
        return screen is null ? NotFound() : View("~/Views/Review/Source.cshtml", screen);
    }

    [HttpPost("/Projects/{id:guid}/Source/Transcribe")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Transcribe([FromRoute] Guid id, CancellationToken cancellation)
    {
        var result = await transcripts.RequestAsync(Owner, id, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return ToSource(id);
    }

    [HttpPost("/Projects/{id:guid}/Source/Transcript/Correct")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Correct([FromRoute] Guid id, CorrectionForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Refused("ReviewError", ToSource(id));
        var result = await transcripts.CorrectAsync(Owner, id, form.ExpectedRevision!.Value, form.LineIndex!.Value,
            form.Text!, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return ToSource(id);
    }

    [HttpPost("/Projects/{id:guid}/Source/Sections")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmSections([FromRoute] Guid id, SectionForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Refused("ReviewError", ToSource(id));
        var result = await sections.ConfirmAsync(Owner, id, form.Takes(), cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return ToSource(id);
    }

    // One click on a transcript proposal (F-003). The page sends the transcript revision it showed and the proposal's
    // key; the server works the proposal out again and refuses a stale page (ERR-005).
    [HttpPost("/Projects/{id:guid}/Source/Proposals")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmProposal([FromRoute] Guid id, ProposalForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Refused("ReviewError", ToSource(id));
        var result = await sections.ConfirmProposalAsync(Owner, id, form.TranscriptRevision!.Value, form.Key!, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null)
        {
            TempData["ReviewError"] = result.Error;
            return ToSource(id);
        }
        return RedirectToAction(nameof(Source), new { id, at = form.FirstStartMs() });
    }

    [HttpPost("/Projects/{id:guid}/Source/Sections/{sectionId:guid}/Remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveSection([FromRoute] Guid id, [FromRoute] Guid sectionId, CancellationToken cancellation)
    {
        var error = await sections.RemoveAsync(Owner, id, sectionId, cancellation);
        if (error == NotYours) return NotFound();
        if (error is not null) TempData["ReviewError"] = error;
        return ToSource(id);
    }

    [HttpPost("/Projects/{id:guid}/Source/Analyze")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Analyze([FromRoute] Guid id, DetectorForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Refused("ReviewError", ToSource(id));   // never replaced by defaults
        var result = await analysis.RequestAsync(Owner, id, form.Settings(), cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return ToSource(id);
    }

    [HttpPost("/Projects/{id:guid}/Plan/Decide")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide([FromRoute] Guid id, DecisionForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Refused("ReviewError", ToSource(id));
        var result = await plans.DecideAsync(Owner, id, form.ExpectedRevision!.Value, form.CandidateId!.Value,
            form.Choice!.Value, form.AcknowledgeFlags, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return form.ReturnUrl is not null && Url.IsLocalUrl(form.ReturnUrl) ? LocalRedirect(form.ReturnUrl) : ToSource(id);
    }

    [HttpPost("/Projects/{id:guid}/Plan/KeepPending")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> KeepPending([FromRoute] Guid id, PlanRevisionForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Refused("ReviewError", ToSource(id));
        var result = await plans.KeepPendingAsync(Owner, id, form.ExpectedRevision!.Value, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return ToSource(id);
    }

    [HttpGet("/Projects/{id:guid}/Plan")]
    public async Task<IActionResult> Plan(Guid id, CancellationToken cancellation)
    {
        var screen = await ScreenAsync(id, cancellation);
        return screen is null ? NotFound() : View("~/Views/Review/Plan.cshtml", screen);
    }

    [HttpPost("/Projects/{id:guid}/Plan/Remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove([FromRoute] Guid id, PlanRangeForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Refused("ApprovalError", ToPlan(id));
        var result = await plans.RemoveAsync(Owner, id, form.ExpectedRevision!.Value, form.StartMs!.Value, form.EndMs!.Value,
            cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ApprovalError"] = result.Error;
        return ToPlan(id);
    }

    [HttpPost("/Projects/{id:guid}/Plan/Restore")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore([FromRoute] Guid id, PlanRangeForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Refused("ApprovalError", ToPlan(id));
        var result = await plans.RestoreAsync(Owner, id, form.ExpectedRevision!.Value, form.StartMs!.Value, form.EndMs!.Value,
            cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ApprovalError"] = result.Error;
        return ToPlan(id);
    }

    [HttpPost("/Projects/{id:guid}/Plan")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve([FromRoute] Guid id, ApprovalForm form, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Refused("ApprovalError", ToPlan(id));
        var result = await plans.ApproveAsync(Owner, id, form.ExpectedRevision!.Value, form.Digest ?? "", form.Reviewed,
            cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null)
        {
            var screen = await ScreenAsync(id, cancellation);
            if (screen is null) return NotFound();
            ViewData["ApprovalError"] = result.Error;
            return View("~/Views/Review/Plan.cshtml", screen);
        }
        return ToPlan(id);
    }

    // The review screens as the view sees them; null means "do not reveal this project exists". proposals: Review
    // Source lists the transcript's possible retakes (the plan screen does not).
    async Task<ReviewScreen?> ScreenAsync(Guid id, CancellationToken cancellation, bool proposals = false,
        string? edit = null, int? focusAt = null)
    {
        var review = await reviews.LoadAsync(Owner, id, cancellation);
        if (review is null) return null;
        var proposed = proposals ? await sections.ProposalsAsync(Owner, id, cancellation) : null;
        return ReviewScreenBuilder.Build(review.Project, review.Source, review.Plan, review.Transcript, review.Sections,
            review.ApprovedAtUtc, proposed, edit, focusAt);
    }
}
