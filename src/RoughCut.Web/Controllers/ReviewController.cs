using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Controllers;

// F-002/F-003/F-004/F-005 live review screens for the signed-in owner. Every unowned, missing, non-Ready or
// deleting project is a plain 404 (ERR-004), so the screens never reveal whether it exists.
[Authorize]
public sealed class ReviewController(PlanService plans, TranscriptService transcripts, SectionService sections,
    AnalysisService analysis, RoughCutDb db, UserManager<IdentityUser> users, IConfiguration configuration,
    RoughCut.Web.Jobs.ProgressService progress) : Controller
{
    const string NotYours = "Sign in or open a project you own.";              // ERR-004
    const string CheckFields = "Check the highlighted fields or time ranges."; // ERR-001

    string Owner => users.GetUserId(User)!;

    string SourcePath(Guid id) => $"/Projects/{id}/Review";
    string PlanPath(Guid id) => $"/Projects/{id}/Export";   // the final cut: check, approve and export

    // A value that is missing or cannot be read binds as 0 (or null) and only marks the model state invalid.
    // Edits never go ahead on such a value: "abc" as a start time must not become 0 (ERR-001).
    IActionResult Unreadable(string errorKey, string path)
    {
        TempData[errorKey] = CheckFields;
        return Redirect(path);
    }

    // edit: a proposal key, whose takes "Edit before confirming" puts in the manual section form. at: show the
    // suggestion that starts at this source millisecond first (the one a proposal confirmation just made).
    [HttpGet("/Projects/{id:guid}/Review")]
    public async Task<IActionResult> Source(Guid id, string? edit, int? at, bool open, CancellationToken cancellation)
    {
        var screen = await ScreenAsync(Owner, id, cancellation, proposals: true, edit, at);
        if (screen is null) return NotFound();

        // While the first automatic analysis is still running, the project's processing screen comes first.
        // open=true is the owner choosing to open the editor anyway.
        if (!open && !screen.Analyzed && configuration.GetValue("Jobs:AutoAnalyze", true)
            && await progress.ForProjectAsync(Owner, id, cancellation) is { Ready: false, Error: null })
            return Redirect($"/Projects/{id}");
        return View("~/Views/Review/Source.cshtml", screen);
    }

    [HttpPost("/Projects/{id:guid}/Source/Transcribe")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Transcribe(Guid id, CancellationToken cancellation)
    {
        var result = await transcripts.RequestAsync(Owner, id, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return Redirect(SourcePath(id));
    }

    [HttpPost("/Projects/{id:guid}/Source/Transcript/Correct")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Correct(Guid id, [BindRequired] int expectedRevision, [BindRequired] int lineIndex,
        string? text, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Unreadable("ReviewError", SourcePath(id));
        var result = await transcripts.CorrectAsync(Owner, id, expectedRevision, lineIndex, text ?? "", cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return Redirect(SourcePath(id));
    }

    [HttpPost("/Projects/{id:guid}/Source/Sections")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmSections(Guid id, long[]? startMs, long[]? endMs, CancellationToken cancellation)
    {
        // Every take needs its own start and end: lists of different lengths are never paired up.
        if (!ModelState.IsValid || (startMs?.Length ?? 0) != (endMs?.Length ?? 0)) return Unreadable("ReviewError", SourcePath(id));
        var takes = (startMs ?? []).Zip(endMs ?? []).Select(pair => new PlanRange(pair.First, pair.Second)).ToList();
        var result = await sections.ConfirmAsync(Owner, id, takes, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return Redirect(SourcePath(id));
    }

    // One click on a transcript proposal (F-003). The page sends the transcript revision it showed and the proposal's
    // key; the server works the proposal out again and refuses a stale page (ERR-005).
    [HttpPost("/Projects/{id:guid}/Source/Proposals")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmProposal(Guid id, [BindRequired] int transcriptRevision, string? key,
        CancellationToken cancellation)
    {
        if (!ModelState.IsValid || RetakeProposer.Ranges(key) is not [var first, ..]) return Unreadable("ReviewError", SourcePath(id));
        var result = await sections.ConfirmProposalAsync(Owner, id, transcriptRevision, key!, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null)
        {
            TempData["ReviewError"] = result.Error;
            return Redirect(SourcePath(id));
        }
        return Redirect($"{SourcePath(id)}?at={first.StartMs}");
    }

    [HttpPost("/Projects/{id:guid}/Source/Sections/{sectionId:guid}/Remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveSection(Guid id, Guid sectionId, CancellationToken cancellation)
    {
        var error = await sections.RemoveAsync(Owner, id, sectionId, cancellation);
        if (error == NotYours) return NotFound();
        if (error is not null) TempData["ReviewError"] = error;
        return Redirect(SourcePath(id));
    }

    [HttpPost("/Projects/{id:guid}/Source/Analyze")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Analyze(Guid id, double? thresholdDbfs, long? minimumMs, long? handleMs,
        CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Unreadable("ReviewError", SourcePath(id));   // never replaced by defaults
        var defaults = DetectorSettings.Default;
        var settings = new DetectorSettings(thresholdDbfs ?? defaults.ThresholdDbfs, minimumMs ?? defaults.MinimumMs,
            handleMs ?? defaults.HandleMs);
        var result = await analysis.RequestAsync(Owner, id, settings, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return Redirect(SourcePath(id));
    }

    [HttpPost("/Projects/{id:guid}/Plan/Decide")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(Guid id, [BindRequired] int expectedRevision, [BindRequired] Guid candidateId,
        string? choice, bool acknowledgeFlags, string? returnUrl, CancellationToken cancellation)
    {
        if (!ModelState.IsValid || !Enum.TryParse<DecisionChoice>(choice, ignoreCase: true, out var decision))
        {
            TempData["ReviewError"] = CheckFields;
            return Redirect(SourcePath(id));
        }

        var result = await plans.DecideAsync(Owner, id, expectedRevision, candidateId, decision, acknowledgeFlags,
            cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return Redirect(returnUrl is not null && Url.IsLocalUrl(returnUrl) ? returnUrl : SourcePath(id));
    }

    [HttpPost("/Projects/{id:guid}/Plan/KeepPending")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> KeepPending(Guid id, [BindRequired] int expectedRevision, string? returnUrl,
        CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Unreadable("ReviewError", SourcePath(id));
        var result = await plans.KeepPendingAsync(Owner, id, expectedRevision, cancellation);
        if (result.Error == NotYours) return NotFound();
        var back = returnUrl is not null && Url.IsLocalUrl(returnUrl) ? returnUrl : SourcePath(id);
        if (result.Error is not null) TempData[back == PlanPath(id) ? "ExportError" : "ReviewError"] = result.Error;
        return Redirect(back);
    }

    // Undo and redo step through the owner's own plan edits (PlanService.UndoAsync). Each is a new plan revision.
    [HttpPost("/Projects/{id:guid}/Plan/Undo")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Undo(Guid id, [BindRequired] int expectedRevision, string? returnUrl, CancellationToken cancellation) =>
        StepAsync(id, expectedRevision, returnUrl, redo: false, cancellation);

    [HttpPost("/Projects/{id:guid}/Plan/Redo")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Redo(Guid id, [BindRequired] int expectedRevision, string? returnUrl, CancellationToken cancellation) =>
        StepAsync(id, expectedRevision, returnUrl, redo: true, cancellation);

    async Task<IActionResult> StepAsync(Guid id, int expectedRevision, string? returnUrl, bool redo, CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Unreadable("ReviewError", SourcePath(id));
        var result = redo
            ? await plans.RedoAsync(Owner, id, expectedRevision, cancellation)
            : await plans.UndoAsync(Owner, id, expectedRevision, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ReviewError"] = result.Error;
        return Redirect(returnUrl is not null && Url.IsLocalUrl(returnUrl) ? returnUrl : SourcePath(id));
    }

    // The cut plan is checked and approved on the final-cut (export) page.
    [HttpGet("/Projects/{id:guid}/Plan")]
    public async Task<IActionResult> Plan(Guid id, CancellationToken cancellation)
    {
        var screen = await ScreenAsync(Owner, id, cancellation);
        return screen is null ? NotFound() : Redirect(PlanPath(id));
    }

    [HttpPost("/Projects/{id:guid}/Plan/Remove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(Guid id, [BindRequired] int expectedRevision, [BindRequired] long startMs,
        [BindRequired] long endMs, string? returnUrl, CancellationToken cancellation)
    {
        var back = returnUrl is not null && Url.IsLocalUrl(returnUrl) ? returnUrl : PlanPath(id);
        var errorKey = back == PlanPath(id) ? "ExportError" : "ReviewError";
        if (!ModelState.IsValid) return Unreadable(errorKey, back);
        var result = await plans.RemoveAsync(Owner, id, expectedRevision, startMs, endMs, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData[errorKey] = result.Error;
        return Redirect(back);
    }

    [HttpPost("/Projects/{id:guid}/Plan/Restore")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(Guid id, [BindRequired] int expectedRevision, [BindRequired] long startMs,
        [BindRequired] long endMs, string? returnUrl, CancellationToken cancellation)
    {
        var back = returnUrl is not null && Url.IsLocalUrl(returnUrl) ? returnUrl : PlanPath(id);
        var errorKey = back == PlanPath(id) ? "ExportError" : "ReviewError";
        if (!ModelState.IsValid) return Unreadable(errorKey, back);
        var result = await plans.RestoreAsync(Owner, id, expectedRevision, startMs, endMs, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData[errorKey] = result.Error;
        return Redirect(back);
    }

    [HttpPost("/Projects/{id:guid}/Plan")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(Guid id, [BindRequired] int expectedRevision, string? digest, bool reviewed,
        CancellationToken cancellation)
    {
        if (!ModelState.IsValid) return Unreadable("ExportError", PlanPath(id));
        var result = await plans.ApproveAsync(Owner, id, expectedRevision, digest ?? "", reviewed, cancellation);
        if (result.Error == NotYours) return NotFound();
        if (result.Error is not null) TempData["ExportError"] = result.Error;
        return Redirect(PlanPath(id));
    }

    // The one place the screens are loaded; null means "do not reveal this project exists". proposals: Review Source
    // lists the transcript's possible retakes (the plan screen does not).
    async Task<ReviewScreen?> ScreenAsync(string owner, Guid id, CancellationToken cancellation, bool proposals = false,
        string? edit = null, int? focusAt = null)
    {
        var plan = await plans.CurrentAsync(owner, id, cancellation);
        if (plan is null) return null;

        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.OwnerId == owner
            && p.State == SourceState.Ready && p.Lifecycle == ProjectLifecycle.Active, cancellation);
        if (project is null) return null;
        var source = await db.Sources.AsNoTracking().SingleOrDefaultAsync(s => s.ProjectId == id, cancellation);
        if (source is null) return null;

        var transcript = await transcripts.CurrentAsync(owner, id, cancellation);
        if (transcript is null) return null;
        var sectionList = await sections.ListAsync(owner, id, cancellation);

        DateTime? approvedAt = plan.ApprovalId is { } approvalId
            ? await db.Approvals.AsNoTracking().Where(a => a.Id == approvalId)
                .Select(a => (DateTime?)a.ApprovedAtUtc).SingleOrDefaultAsync(cancellation)
            : null;

        var proposed = proposals ? await sections.ProposalsAsync(owner, id, cancellation) : null;
        return ReviewScreenBuilder.Build(project, source, plan, transcript, sectionList, approvedAt, proposed, edit, focusAt);
    }
}
