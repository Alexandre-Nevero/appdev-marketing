using System.ComponentModel.DataAnnotations;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Models.Forms;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Tests;

// The review and export forms' Data Annotations (ERR-001): a required field that is missing, or a value outside its
// limit, makes the form invalid, so the controller refuses it before any service runs. The limits are the services' own.
public sealed class FormModelTests
{
    static bool Valid(object form) =>
        Validator.TryValidateObject(form, new ValidationContext(form), null, validateAllProperties: true);

    // Transcript correction (FRD F-002): the revision, the line and non-blank words are all needed.
    [Test]
    public void A_correction_needs_its_revision_line_and_words()
    {
        CorrectionForm Form() => new() { ExpectedRevision = 1, LineIndex = 0, Text = "Fixed." };

        Assert.That(Valid(Form()), Is.True);
        Assert.That(Valid(new CorrectionForm { LineIndex = 0, Text = "Fixed." }), Is.False);
        Assert.That(Valid(new CorrectionForm { ExpectedRevision = 1, Text = "Fixed." }), Is.False);
        Assert.That(Valid(new CorrectionForm { ExpectedRevision = 1, LineIndex = 0 }), Is.False);
        Assert.That(Valid(new CorrectionForm { ExpectedRevision = 1, LineIndex = 0, Text = "   " }), Is.False);
    }

    // Manual section (FRD F-003): at least two takes, each with its own start and end, paired in order.
    [Test]
    public void A_section_pairs_each_start_with_its_end()
    {
        var form = new SectionForm { StartMs = [0, 4000], EndMs = [1000, 5000] };

        Assert.That(Valid(form), Is.True);
        Assert.That(form.Takes(), Is.EqualTo(new[] { new PlanRange(0, 1000), new PlanRange(4000, 5000) }));
    }

    [Test]
    public void A_section_without_two_complete_takes_is_refused()
    {
        Assert.That(Valid(new SectionForm { EndMs = [1000, 5000] }), Is.False);
        Assert.That(Valid(new SectionForm { StartMs = [0, 4000] }), Is.False);
        Assert.That(Valid(new SectionForm { StartMs = [0], EndMs = [1000] }), Is.False);
        // Three starts, two ends: pairing them up would silently drop a take.
        Assert.That(Valid(new SectionForm { StartMs = [0, 2000, 4000], EndMs = [1000, 3000] }), Is.False);
    }

    // Proposal confirmation (FRD F-003): the key must name at least two takes, each ending after it starts.
    [Test]
    public void A_proposal_key_names_its_takes_and_where_the_first_starts()
    {
        var form = new ProposalForm { TranscriptRevision = 1, Key = "1000-2000|3000-4000" };

        Assert.That(Valid(form), Is.True);
        Assert.That(form.FirstStartMs(), Is.EqualTo(1000));
        Assert.That(Valid(new ProposalForm { Key = "1000-2000|3000-4000" }), Is.False);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("1000-2000")]
    [TestCase("not-a-key")]
    [TestCase("2000-1000|3000-4000")]
    [TestCase("-1000-2000|3000-4000")]
    public void A_proposal_key_that_names_no_takes_is_refused(string? key)
    {
        Assert.That(Valid(new ProposalForm { TranscriptRevision = 1, Key = key }), Is.False);
    }

    // Detector settings (FRD Q:detector): threshold [-60, -20] dBFS, minimum [500, 5000] ms, padding [100, 1000] ms,
    // limits included. The form refuses exactly what DetectorSettings.Problems() refuses, so neither clamps.
    [TestCase(-60.0, null, null, true)]
    [TestCase(-20.0, null, null, true)]
    [TestCase(-60.1, null, null, false)]
    [TestCase(-19.9, null, null, false)]
    [TestCase(double.NaN, null, null, false)]
    [TestCase(double.PositiveInfinity, null, null, false)]
    [TestCase(double.NegativeInfinity, null, null, false)]
    [TestCase(null, 500L, null, true)]
    [TestCase(null, 5000L, null, true)]
    [TestCase(null, 499L, null, false)]
    [TestCase(null, 5001L, null, false)]
    [TestCase(null, 10_000_000_000L, null, false)]
    [TestCase(null, null, 100L, true)]
    [TestCase(null, null, 1000L, true)]
    [TestCase(null, null, 99L, false)]
    [TestCase(null, null, 1001L, false)]
    public void Detector_settings_are_refused_outside_their_limits(double? threshold, long? minimum, long? handle, bool valid)
    {
        var form = new DetectorForm { ThresholdDbfs = threshold, MinimumMs = minimum, HandleMs = handle };

        Assert.That(Valid(form), Is.EqualTo(valid));
        Assert.That(form.Settings().Problems(), valid ? Is.Empty : Is.Not.Empty);
    }

    [Test]
    public void Empty_detector_settings_take_the_defaults()
    {
        var form = new DetectorForm();

        Assert.That(Valid(form), Is.True);
        Assert.That(form.Settings(), Is.EqualTo(DetectorSettings.Default));
    }

    // Suggestion decision (FRD F-004): revision, suggestion and a defined choice are needed.
    [Test]
    public void A_decision_needs_its_revision_suggestion_and_a_defined_choice()
    {
        var candidate = Guid.NewGuid();

        Assert.That(Valid(new DecisionForm { ExpectedRevision = 0, CandidateId = candidate, Choice = DecisionChoice.Keep }),
            Is.True);
        Assert.That(Valid(new DecisionForm { CandidateId = candidate, Choice = DecisionChoice.Keep }), Is.False);
        Assert.That(Valid(new DecisionForm { ExpectedRevision = 0, Choice = DecisionChoice.Keep }), Is.False);
        Assert.That(Valid(new DecisionForm { ExpectedRevision = 0, CandidateId = candidate }), Is.False);
        Assert.That(Valid(new DecisionForm { ExpectedRevision = 0, CandidateId = candidate, Choice = (DecisionChoice)7 }),
            Is.False);
    }

    [Test]
    public void Keeping_the_rest_needs_the_plan_revision()
    {
        Assert.That(Valid(new PlanRevisionForm { ExpectedRevision = 0 }), Is.True);
        Assert.That(Valid(new PlanRevisionForm()), Is.False);
    }

    // Manual cut (FRD F-004): source times start at 0 and are never negative.
    [TestCase(0L, 1L, true)]
    [TestCase(1000L, long.MaxValue, true)]
    [TestCase(-1L, 1000L, false)]
    [TestCase(0L, -1L, false)]
    [TestCase(null, 1000L, false)]
    [TestCase(0L, null, false)]
    public void A_manual_cut_needs_a_non_negative_start_and_end(long? start, long? end, bool valid)
    {
        Assert.That(Valid(new PlanRangeForm { ExpectedRevision = 0, StartMs = start, EndMs = end }), Is.EqualTo(valid));
    }

    [Test]
    public void A_manual_cut_needs_the_plan_revision()
    {
        Assert.That(Valid(new PlanRangeForm { StartMs = 0, EndMs = 1000 }), Is.False);
    }

    // Approval (FRD F-005): only the revision is a form rule. An unticked "I reviewed" (ERR-008) and a stale digest
    // (ERR-005) pass the form, so PlanService answers them on the plan page.
    [Test]
    public void Approval_needs_only_the_plan_revision_from_the_form()
    {
        Assert.That(Valid(new ApprovalForm { ExpectedRevision = 3 }), Is.True);
        Assert.That(Valid(new ApprovalForm { Digest = "abc", Reviewed = true }), Is.False);
    }

    [Test]
    public void A_render_needs_the_approval_it_renders()
    {
        Assert.That(Valid(new RenderForm { ApprovalId = Guid.NewGuid() }), Is.True);
        Assert.That(Valid(new RenderForm()), Is.False);
    }

    // Delete (FRD F-008): only a ticked confirmation passes, and the refusal names what is missing.
    [Test]
    public void Deleting_needs_the_confirmation_ticked()
    {
        var unticked = new DeleteProjectForm();
        var errors = new List<ValidationResult>();

        Assert.That(Valid(new DeleteProjectForm { Confirm = true }), Is.True);
        Assert.That(Validator.TryValidateObject(unticked, new ValidationContext(unticked), errors, validateAllProperties: true), Is.False);
        Assert.That(errors.Select(e => e.ErrorMessage), Is.EqualTo(new[] { "Confirm that you want to delete this project." }));
    }

    // The sample's approval: the review box must be ticked; acknowledging no flagged cut is a plan question, not a form one.
    [Test]
    public void A_sample_approval_needs_the_review_box_ticked()
    {
        Assert.That(Valid(new SampleApprovalForm { Reviewed = true }), Is.True);
        Assert.That(new SampleApprovalForm().Acknowledged, Is.Empty);
        Assert.That(Valid(new SampleApprovalForm { Acknowledged = [1] }), Is.False);
    }
}
