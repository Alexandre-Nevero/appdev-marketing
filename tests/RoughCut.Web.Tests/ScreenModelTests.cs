using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// Pure unit tests for computed domain decisions on ReviewScreen, ExportScreen, and Job (no WebApplicationFactory, no DB).
public sealed class ScreenModelTests
{
    static readonly Guid LiveProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    static readonly Guid ActiveJobId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    static readonly DateTimeOffset FixedTime = new(2026, 11, 24, 14, 5, 0, TimeSpan.Zero);

    static ReviewScreen BasePlan(
        ApprovalState approval = ApprovalState.Draft,
        string? state = null,
        Guid? projectId = null,
        IReadOnlyList<Suggestion>? suggestions = null,
        IReadOnlyList<TimeRange>? manualRemoved = null,
        int sourceMs = 10_000) => new()
        {
            Title = "Test Clip",
            Plan = 2,
            SourceMs = sourceMs,
            Approval = approval,
            State = state,
            ProjectId = projectId,
            ExportName = "rough-cut.mp4",
            SourceHref = "/Projects/1/Review",
            PlanHref = "/Projects/1/Plan",
            ExportHref = "/Projects/1/Export",
            Suggestions = suggestions ?? [],
            ManualRemoved = manualRemoved ?? [],
        };

    static Suggestion Quiet(int number, int start, int end, Decision decision) =>
        new(number, SuggestionKind.QuietSection, new(start, end), decision, "Quiet section");

    static Suggestion Repeat(int number, Decision decision, int? usedTake = null, string? flag = null) =>
        new(number, SuggestionKind.RepeatedTake, new(1_000, 6_000), decision, "Repeated take")
        {
            Takes =
            [
                new(1, new(1_000, 3_000), "First take"),
                new(2, new(4_000, 6_000), "Second take"),
            ],
            UsedTake = usedTake,
            Flag = flag,
        };

    static ExportScreen BaseExport(
        ReviewScreen? plan = null,
        JobState render = JobState.Queued,
        string? state = null,
        Guid? projectId = null,
        Guid? activeJobId = null,
        string? videoDownloadUrl = null,
        int processedMs = 0,
        string? stage = null,
        IReadOnlyList<ExportFile>? files = null,
        IReadOnlyList<Job>? jobs = null) => new()
        {
            Plan = plan ?? BasePlan(approval: ApprovalState.Approved, projectId: projectId, suggestions: [Quiet(1, 2_000, 4_000, Decision.Removed)]),
            Render = render,
            State = state,
            ProjectId = projectId,
            ActiveJobId = activeJobId,
            VideoDownloadUrl = videoDownloadUrl,
            ProcessedMs = processedMs,
            Stage = stage,
            Files = files ?? [],
            Jobs = jobs ?? [],
        };

    // ---- ReviewScreen approval decisions (BR-001, BR-004) --------------------------------------

    [Test]
    public void Draft_plan_with_no_pending_items_or_blockers_can_be_approved()
    {
        // Act
        var plan = BasePlan(suggestions: [Quiet(1, 2_000, 4_000, Decision.Removed)], projectId: LiveProjectId);

        // Assert
        Assert.That(plan.IsLive, Is.True);
        Assert.That(plan.IsApproved, Is.False);
        Assert.That(plan.IsRevoked, Is.False);
        Assert.That(plan.ApprovalBlocker, Is.Null);
        Assert.That(plan.ApprovalStage, Is.EqualTo(PlanApprovalStage.Ready));
        Assert.That(plan.CanApprove, Is.True);
        Assert.That(plan.ApprovalStatusLabel, Is.EqualTo("Not approved yet"));
        Assert.That(plan.ApprovalHeading, Is.EqualTo("Approve this cut"));
        Assert.That(plan.FlaggedCutGuidance, Is.EqualTo("Hear the cut before you approve."));
        Assert.That(plan.HasCuts, Is.True);
        Assert.That(plan.RemovedMs, Is.EqualTo(2_000));
        Assert.That(plan.ReviewConfirmationLabel, Is.EqualTo("I reviewed the cuts in context and checked them."));
    }

    [Test]
    public void All_kept_draft_plan_can_be_approved_with_whole_recording_confirmation_copy()
    {
        // Act
        var plan = BasePlan(suggestions: [Quiet(1, 2_000, 4_000, Decision.Kept)]);

        // Assert
        Assert.That(plan.IsLive, Is.False);
        Assert.That(plan.HasCuts, Is.False);
        Assert.That(plan.RemovedMs, Is.EqualTo(0));
        Assert.That(plan.CanApprove, Is.True);
        Assert.That(plan.ApprovalStage, Is.EqualTo(PlanApprovalStage.Ready));
        Assert.That(plan.ReviewConfirmationLabel, Is.EqualTo("I checked that the whole recording stays."));
        Assert.That(plan.KeptSuggestions, Has.Count.EqualTo(1));
        Assert.That(plan.RemovedCuts, Is.Empty);
    }

    [Test]
    public void Pending_suggestions_refuse_approval_even_when_other_ranges_are_kept()
    {
        // Act
        var plan = BasePlan(suggestions: [Quiet(1, 1_000, 2_000, Decision.Pending), Quiet(2, 3_000, 4_000, Decision.Removed)]);

        // Assert
        Assert.That(plan.CanApprove, Is.False);
        Assert.That(plan.ApprovalStage, Is.EqualTo(PlanApprovalStage.PendingSuggestions));
        Assert.That(plan.ApprovalBlocker, Is.Null);
    }

    [TestCase("conflict", "This project changed. Review the current version.", "Go back to Review to check the choices before approving.")]
    [TestCase("no-kept", "Check the highlighted fields or time ranges.", "Keep at least part of the recording before you approve.")]
    public void Blocked_plan_states_expose_blocker_and_refuse_approval(string state, string summary, string detail)
    {
        // Act
        var plan = BasePlan(state: state);

        // Assert
        Assert.That(plan.ApprovalBlocker, Is.EqualTo(new PlanBlocker(summary, detail)));
        Assert.That(plan.ApprovalBlockedDetail, Is.EqualTo(detail));
        Assert.That(plan.ApprovalStage, Is.EqualTo(PlanApprovalStage.Blocked));
        Assert.That(plan.CanApprove, Is.False);
    }

    [Test]
    public void Pending_suggestions_take_stage_precedence_while_preserving_top_blocker()
    {
        // Act
        var plan = BasePlan(state: "conflict", suggestions: [Quiet(1, 1_000, 2_000, Decision.Pending)]);

        // Assert
        Assert.That(plan.ApprovalBlocker, Is.Not.Null);
        Assert.That(plan.ApprovalStage, Is.EqualTo(PlanApprovalStage.PendingSuggestions));
        Assert.That(plan.CanApprove, Is.False);
    }

    [Test]
    public void Zero_remaining_runtime_blocks_approval_with_fallback_detail()
    {
        // Act
        var plan = BasePlan(manualRemoved: [new(0, 10_000)], sourceMs: 10_000);

        // Assert
        Assert.That(plan.RuntimeMs, Is.EqualTo(0));
        Assert.That(plan.ApprovalBlocker, Is.Null);
        Assert.That(plan.ApprovalStage, Is.EqualTo(PlanApprovalStage.Blocked));
        Assert.That(plan.CanApprove, Is.False);
        Assert.That(plan.ApprovalBlockedDetail, Is.EqualTo("This plan cannot be approved yet."));
    }

    [Test]
    public void Already_approved_plan_reports_approved_stage_and_disables_reapproval()
    {
        // Act
        var plan = BasePlan(approval: ApprovalState.Approved, suggestions: [Quiet(1, 1_000, 2_000, Decision.Removed)]);

        // Assert
        Assert.That(plan.IsApproved, Is.True);
        Assert.That(plan.IsRevoked, Is.False);
        Assert.That(plan.ApprovalStage, Is.EqualTo(PlanApprovalStage.Approved));
        Assert.That(plan.CanApprove, Is.False);
        Assert.That(plan.ApprovalStatusLabel, Is.EqualTo("Approved"));
        Assert.That(plan.ApprovalHeading, Is.EqualTo("Cut approved"));
        Assert.That(plan.FlaggedCutGuidance, Is.EqualTo("This cut was flagged when it was approved."));
    }

    [Test]
    public void Revoked_plan_marks_revoked_and_allows_reapproval_once_decided_and_unblocked()
    {
        var decided = BasePlan(approval: ApprovalState.Revoked, suggestions: [Quiet(1, 1_000, 2_000, Decision.Removed)]);
        var stillPending = BasePlan(approval: ApprovalState.Revoked, suggestions: [Quiet(1, 1_000, 2_000, Decision.Pending)]);

        Assert.That(decided.IsRevoked, Is.True);
        Assert.That(decided.IsApproved, Is.False);
        Assert.That(decided.ApprovalStatusLabel, Is.EqualTo("Approval revoked"));
        Assert.That(decided.ApprovalHeading, Is.EqualTo("Approve this cut"));
        Assert.That(decided.ApprovalStage, Is.EqualTo(PlanApprovalStage.Ready));
        Assert.That(decided.CanApprove, Is.True);

        Assert.That(stillPending.IsRevoked, Is.True);
        Assert.That(stillPending.ApprovalStage, Is.EqualTo(PlanApprovalStage.PendingSuggestions));
        Assert.That(stillPending.CanApprove, Is.False);
    }

    [Test]
    public void RemovedCuts_orders_by_source_start_matches_takes_and_marks_only_first_flagged_range_per_suggestion()
    {
        var threeTakesFlagged = new Suggestion(1, SuggestionKind.RepeatedTake, new(500, 8_000), Decision.Removed, "Three takes")
        {
            Takes =
            [
                new(1, new(500, 1_500), "one"),
                new(2, new(4_000, 5_000), "two"),
                new(3, new(7_000, 8_000), "three"),
            ],
            UsedTake = 2,
            Flag = "Numbers differ",
        };
        var middleQuiet = Quiet(2, 2_000, 3_000, Decision.Removed);
        var keptRepeat = Repeat(3, Decision.Kept);

        var plan = BasePlan(suggestions: [middleQuiet, threeTakesFlagged, keptRepeat]);

        Assert.That(plan.KeptSuggestions.Select(s => s.Number), Is.EqualTo(new[] { 3 }));
        var cuts = plan.RemovedCuts;
        Assert.That(cuts, Has.Count.EqualTo(3));

        Assert.That(cuts[0].Range, Is.EqualTo(new TimeRange(500, 1_500)));
        Assert.That(cuts[0].RemovedTake?.Number, Is.EqualTo(1));
        Assert.That(cuts[0].KeptTake?.Number, Is.EqualTo(2));
        Assert.That(cuts[0].FirstFlaggedRange, Is.True);

        Assert.That(cuts[1].Range, Is.EqualTo(new TimeRange(2_000, 3_000)));
        Assert.That(cuts[1].RemovedTake, Is.Null);
        Assert.That(cuts[1].KeptTake, Is.Null);
        Assert.That(cuts[1].FirstFlaggedRange, Is.False);

        Assert.That(cuts[2].Range, Is.EqualTo(new TimeRange(7_000, 8_000)));
        Assert.That(cuts[2].RemovedTake?.Number, Is.EqualTo(3));
        Assert.That(cuts[2].KeptTake?.Number, Is.EqualTo(2));
        Assert.That(cuts[2].FirstFlaggedRange, Is.False);
    }

    // ---- ExportScreen state machine, completion rules (BR-006), and labels ---------------------

    [Test]
    public void Unapproved_export_requests_approval_first_and_hides_status_word()
    {
        // Act
        var screen = BaseExport(plan: BasePlan(approval: ApprovalState.Draft, projectId: LiveProjectId), projectId: LiveProjectId);

        // Assert
        Assert.That(screen.IsPlanApproved, Is.False);
        Assert.That(screen.IsDone, Is.False);
        Assert.That(screen.Panel, Is.EqualTo(ExportPanel.NeedsApproval));
        Assert.That(screen.Heading, Is.EqualTo("Download your video"));
        Assert.That(screen.StatusWord, Is.Null);
        Assert.That(screen.Lede(), Is.EqualTo("Check what comes out and approve the cut before making a video."));
        Assert.That(screen.ProjectBarContext, Is.Not.Null);
        Assert.That(screen.CanStartRender, Is.False);
        Assert.That(screen.ShowProcessingHistory, Is.False);
    }

    [Test]
    public void Live_approved_export_with_no_job_is_ready_to_render_with_make_my_video_label()
    {
        // Act
        var screen = BaseExport(render: JobState.Queued, projectId: LiveProjectId);

        // Assert
        Assert.That(screen.IsLive, Is.True);
        Assert.That(screen.IsSample, Is.False);
        Assert.That(screen.IsDone, Is.False);
        Assert.That(screen.CanStartRender, Is.True);
        Assert.That(screen.CanRetryRender, Is.False);
        Assert.That(screen.Panel, Is.EqualTo(ExportPanel.ReadyToRender));
        Assert.That(screen.RenderActionLabel, Is.EqualTo("Make my video"));
        Assert.That(screen.Heading, Is.EqualTo("Download your video"));
        Assert.That(screen.Lede(), Is.EqualTo("A new file is made from the plan you approved."));
        Assert.That(screen.StatusWord, Is.Null);
    }

    [Test]
    public void Live_succeeded_render_without_video_url_is_not_done_per_honest_completion()
    {
        // Act
        var screen = BaseExport(render: JobState.Succeeded, projectId: LiveProjectId, videoDownloadUrl: null);

        // Assert
        Assert.That(screen.IsDone, Is.False);
        Assert.That(screen.Panel, Is.EqualTo(ExportPanel.ReadyToRender));
        Assert.That(screen.StatusWord, Is.Null);
    }

    [Test]
    public void Live_succeeded_render_with_video_url_is_done_and_exposes_download_metadata()
    {
        var files = new ExportFile[]
        {
            new("rough-cut.mp4", "video", "1,234 KB", "MP4"),
            new("export-package.zip", "package", "42 KB", "ZIP"),
        };
        var jobs = new Job[] { new("Render", JobState.Succeeded, "Verified", FixedTime) };
        var screen = BaseExport(
            render: JobState.Succeeded,
            projectId: LiveProjectId,
            videoDownloadUrl: "/Exports/1/video",
            files: files,
            jobs: jobs);

        Assert.That(screen.IsDone, Is.True);
        Assert.That(screen.IsSampleNoCut, Is.False);
        Assert.That(screen.Panel, Is.EqualTo(ExportPanel.Ready));
        Assert.That(screen.Heading, Is.EqualTo("Your video is ready"));
        Assert.That(screen.StatusWord, Is.EqualTo("succeeded"));
        Assert.That(screen.DownloadName, Is.EqualTo("rough-cut.mp4"));
        Assert.That(screen.VideoFile, Is.EqualTo(files[0]));
        Assert.That(screen.DownloadButtonLabel, Is.EqualTo("Download MP4 · 1,234 KB"));
        Assert.That(screen.Lede(loopbackOnly: true), Is.EqualTo("Cutlist made a new file. Your original stays on this computer and is never changed."));
        Assert.That(screen.Lede(loopbackOnly: false), Is.EqualTo("Cutlist made a new file. Your original stays on the Cutlist server and is never changed."));
        Assert.That(screen.ShowProcessingHistory, Is.True);
    }

    [Test]
    public void Live_download_button_label_omits_size_when_video_file_is_absent()
    {
        // Act
        var screen = BaseExport(render: JobState.Succeeded, projectId: LiveProjectId, videoDownloadUrl: "/Exports/1/video");

        // Assert
        Assert.That(screen.VideoFile, Is.Null);
        Assert.That(screen.DownloadButtonLabel, Is.EqualTo("Download MP4"));
    }

    [Test]
    public void Sample_done_export_with_cuts_and_without_cuts_produce_distinct_panels_and_copy()
    {
        var withCuts = BaseExport(render: JobState.Succeeded, state: "ready", projectId: null);
        var noCuts = BaseExport(
            plan: BasePlan(approval: ApprovalState.Approved, suggestions: [Quiet(1, 1_000, 2_000, Decision.Kept)]),
            render: JobState.Succeeded,
            state: "ready",
            projectId: null);

        Assert.That(withCuts.IsSample, Is.True);
        Assert.That(withCuts.IsDone, Is.True);
        Assert.That(withCuts.IsSampleNoCut, Is.False);
        Assert.That(withCuts.Panel, Is.EqualTo(ExportPanel.Ready));
        Assert.That(withCuts.Heading, Is.EqualTo("Your sample cut is ready"));
        Assert.That(withCuts.DownloadName, Is.EqualTo("sample-cut.mp4"));
        Assert.That(withCuts.DownloadButtonLabel, Is.EqualTo("Download MP4"));
        Assert.That(withCuts.StatusWord, Is.EqualTo("succeeded"));
        Assert.That(withCuts.Lede(loopbackOnly: true), Does.Contain("on this computer after you approve."));
        Assert.That(withCuts.Lede(loopbackOnly: false), Does.Contain("on the Cutlist server after you approve."));

        Assert.That(noCuts.IsDone, Is.True);
        Assert.That(noCuts.IsSampleNoCut, Is.True);
        Assert.That(noCuts.Panel, Is.EqualTo(ExportPanel.SampleNoCut));
        Assert.That(noCuts.Heading, Is.EqualTo("Nothing comes out"));
        Assert.That(noCuts.Lede(), Is.EqualTo("Every suggestion is kept, so there is no shorter video."));
        Assert.That(noCuts.StatusWord, Is.EqualTo("succeeded"));
    }

    [Test]
    public void Live_active_render_job_tracks_stage_clamped_progress_and_headings()
    {
        var queued = BaseExport(render: JobState.Queued, projectId: LiveProjectId, activeJobId: ActiveJobId);
        var runningZero = BaseExport(render: JobState.Running, projectId: LiveProjectId, activeJobId: ActiveJobId, processedMs: 0, stage: "Rendering kept ranges");
        var runningPastEnd = BaseExport(render: JobState.Running, projectId: LiveProjectId, activeJobId: ActiveJobId, processedMs: 99_000, stage: null);
        var cancelling = BaseExport(render: JobState.CancelRequested, projectId: LiveProjectId, activeJobId: ActiveJobId, processedMs: 3_000);

        Assert.That(queued.HasActiveJob, Is.True);
        Assert.That(queued.Panel, Is.EqualTo(ExportPanel.ActiveJob));
        Assert.That(queued.JobHeading, Is.EqualTo("Waiting to start"));
        Assert.That(queued.IsRenderRunning, Is.False);
        Assert.That(queued.StatusWord, Is.Null);
        Assert.That(queued.Heading, Is.EqualTo("Download your video"));

        Assert.That(runningZero.Panel, Is.EqualTo(ExportPanel.ActiveJob));
        Assert.That(runningZero.IsRenderRunning, Is.True);
        Assert.That(runningZero.HasProcessedDuration, Is.False);
        Assert.That(runningZero.ClampedProcessedMs, Is.EqualTo(0));
        Assert.That(runningZero.JobHeading, Is.EqualTo("Rendering kept ranges"));
        Assert.That(runningZero.Heading, Is.EqualTo("Making your video"));
        Assert.That(runningZero.StatusWord, Is.EqualTo("running"));
        Assert.That(runningZero.Lede(), Does.Contain("rendering exactly the plan you approved"));

        Assert.That(runningPastEnd.HasProcessedDuration, Is.True);
        Assert.That(runningPastEnd.ClampedProcessedMs, Is.EqualTo(runningPastEnd.Plan.RuntimeMs));
        Assert.That(runningPastEnd.JobHeading, Is.EqualTo("Making your video"));

        Assert.That(cancelling.Panel, Is.EqualTo(ExportPanel.ActiveJob));
        Assert.That(cancelling.JobHeading, Is.EqualTo("Cancelling the render"));
        Assert.That(cancelling.HasProcessedDuration, Is.False);
        Assert.That(cancelling.ClampedProcessedMs, Is.EqualTo(0));
        Assert.That(cancelling.StatusWord, Is.Null);
    }

    [Test]
    public void Sample_running_export_selects_sample_running_panel_and_copy()
    {
        // Act
        var screen = BaseExport(render: JobState.Running, state: "running", projectId: null, processedMs: 4_000, stage: "Rendering kept ranges");

        // Assert
        Assert.That(screen.HasActiveJob, Is.False);
        Assert.That(screen.IsRenderRunning, Is.True);
        Assert.That(screen.Panel, Is.EqualTo(ExportPanel.SampleRunning));
        Assert.That(screen.Heading, Is.EqualTo("Making your video"));
        Assert.That(screen.Lede(), Is.EqualTo("Preview the render stage for this approved sample plan."));
        Assert.That(screen.StatusWord, Is.EqualTo("running"));
        Assert.That(screen.HasProcessedDuration, Is.True);
        Assert.That(screen.ClampedProcessedMs, Is.EqualTo(4_000));
    }

    [Test]
    public void Failed_interrupted_and_cancelled_renders_expose_failure_copy_retry_gates_and_status_words()
    {
        var failed = BaseExport(render: JobState.Failed, projectId: LiveProjectId);
        var failedWithActiveJob = BaseExport(render: JobState.Failed, projectId: LiveProjectId, activeJobId: ActiveJobId);
        var interrupted = BaseExport(render: JobState.Failed, state: "interrupted", projectId: null);
        var cancelled = BaseExport(render: JobState.Cancelled, projectId: LiveProjectId);

        Assert.That(failed.Panel, Is.EqualTo(ExportPanel.Failed));
        Assert.That(failed.IsRenderFailedOrCancelled, Is.True);
        Assert.That(failed.CanRetryRender, Is.True);
        Assert.That(failed.RenderActionLabel, Is.EqualTo("Retry render"));
        Assert.That(failed.Heading, Is.EqualTo("Your video was not made"));
        Assert.That(failed.StatusWord, Is.EqualTo("failed"));
        Assert.That(failed.FailureDetail, Is.EqualTo("Cutlist could not verify that the new video matches the cuts you approved."));

        Assert.That(failedWithActiveJob.Panel, Is.EqualTo(ExportPanel.Failed));
        Assert.That(failedWithActiveJob.CanRetryRender, Is.False);

        Assert.That(interrupted.Panel, Is.EqualTo(ExportPanel.Failed));
        Assert.That(interrupted.CanRetryRender, Is.False);
        Assert.That(interrupted.FailureDetail, Is.EqualTo("Cutlist stopped before finishing the video."));
        Assert.That(interrupted.StatusWord, Is.EqualTo("failed"));

        Assert.That(cancelled.Panel, Is.EqualTo(ExportPanel.Cancelled));
        Assert.That(cancelled.CanRetryRender, Is.True);
        Assert.That(cancelled.RenderActionLabel, Is.EqualTo("Retry render"));
        Assert.That(cancelled.StatusWord, Is.EqualTo("cancelled"));
        Assert.That(cancelled.Lede(), Is.EqualTo("The approved cut is still here. Nothing new was published, so there is nothing to download."));
    }

    [Test]
    public void Stale_cleanup_and_deleted_states_block_download_and_hide_project_bar_when_blocked()
    {
        var jobs = new Job[] { new("Render", JobState.Succeeded, "Superseded", FixedTime) };
        var stale = BaseExport(plan: BasePlan(approval: ApprovalState.Revoked, projectId: LiveProjectId), render: JobState.Succeeded, state: "stale", projectId: LiveProjectId, jobs: jobs);
        var cleanup = BaseExport(render: JobState.Succeeded, state: "cleanup", projectId: LiveProjectId, videoDownloadUrl: "/Exports/1/video", jobs: jobs);
        var deleted = BaseExport(render: JobState.Succeeded, state: "deleted", projectId: LiveProjectId, videoDownloadUrl: "/Exports/1/video", jobs: jobs);

        Assert.That(stale.IsStale, Is.True);
        Assert.That(stale.IsBlocked, Is.False);
        Assert.That(stale.IsDone, Is.False);
        Assert.That(stale.Panel, Is.EqualTo(ExportPanel.Stale));
        Assert.That(stale.Heading, Is.EqualTo("Review the current version"));
        Assert.That(stale.StatusWord, Is.EqualTo("stale"));
        Assert.That(stale.ProjectBarContext, Is.Not.Null);
        Assert.That(stale.ShowProcessingHistory, Is.True);

        Assert.That(cleanup.IsCleanupIncomplete, Is.True);
        Assert.That(cleanup.IsBlocked, Is.True);
        Assert.That(cleanup.IsDone, Is.False);
        Assert.That(cleanup.Panel, Is.EqualTo(ExportPanel.CleanupIncomplete));
        Assert.That(cleanup.Heading, Is.EqualTo("Cleanup did not finish"));
        Assert.That(cleanup.StatusWord, Is.EqualTo("cleanup"));
        Assert.That(cleanup.ProjectBarContext, Is.Null);
        Assert.That(cleanup.ShowProcessingHistory, Is.False);

        Assert.That(deleted.IsDeleted, Is.True);
        Assert.That(deleted.IsBlocked, Is.True);
        Assert.That(deleted.IsDone, Is.False);
        Assert.That(deleted.Panel, Is.EqualTo(ExportPanel.Deleted));
        Assert.That(deleted.Heading, Is.EqualTo("This project was deleted"));
        Assert.That(deleted.StatusWord, Is.EqualTo("deleted"));
        Assert.That(deleted.ProjectBarContext, Is.Null);
        Assert.That(deleted.ShowProcessingHistory, Is.False);
    }

    [TestCase(JobState.Queued, "queued")]
    [TestCase(JobState.Running, "running")]
    [TestCase(JobState.CancelRequested, "cancel_requested")]
    [TestCase(JobState.Cancelled, "cancelled")]
    [TestCase(JobState.Succeeded, "succeeded")]
    [TestCase(JobState.Failed, "failed")]
    public void Job_state_words_match_FRD_job_state_names(JobState state, string expected)
    {
        // Act
        var job = new Job("Render", state, "Detail", FixedTime);

        // Assert
        Assert.That(ExportScreen.FormatJobState(state), Is.EqualTo(expected));
        Assert.That(job.StateWord, Is.EqualTo(expected));
    }

    [Test]
    public void OriginalStorageNote_switches_between_local_and_hosted_wording()
    {
        // Act
        var screen = BaseExport(projectId: LiveProjectId);

        // Assert
        Assert.That(screen.OriginalStorageNote(loopbackOnly: true), Is.EqualTo("Your original stays on this computer and is never changed."));
        Assert.That(screen.OriginalStorageNote(loopbackOnly: false), Is.EqualTo("Your original stays on the Cutlist server and is never changed."));
    }
}
