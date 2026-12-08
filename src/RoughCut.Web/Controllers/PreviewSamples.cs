using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// Sample data for /preview/* (development only) and the public /demo screens. Every screen that
// shows it says it is sample data.
public static class PreviewSamples
{
    static readonly DateTimeOffset Day = new(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);

    public static readonly ProjectSummary[] Projects =
    [
        new("Lesson 4 - Recursion explained", SourceState.Ready, Day.AddHours(14).AddMinutes(5),
            new MediaFacts(TimeSpan.FromSeconds(402), "H.264", "AAC", 30, 1920, 1080), ReviewUrl: "/preview/source", Pending: 2),
        new("Channel intro retake", SourceState.Validating, Day.AddHours(9).AddMinutes(12)),
        new("Q&A answers, batch 2", SourceState.Rejected, Day.AddDays(-2).AddHours(17).AddMinutes(40),
            RejectionReason: "Variable frame rate detected. The supported format needs a constant 30 fps."),
        new("Product walkthrough", SourceState.Uploading, Day.AddHours(10).AddMinutes(2)),
        new("Office hours: every question about async/await, cancellation tokens and why my demo froze halfway",
            SourceState.Ready, Day.AddDays(-6).AddHours(11).AddMinutes(30),
            new MediaFacts(TimeSpan.FromSeconds(587), "H.264", "AAC", 30, 1280, 720), ReviewUrl: "/preview/plan?d1=t2&d2=t4&d3=removed", Pending: 0),
    ];

    static TimeRange R(double from, double to) => new((int)Math.Round(from * 1000), (int)Math.Round(to * 1000));

    // Episode 12: one 9:12 talking-head recording with two repeated takes and two quiet sections.
    public static ReviewScreen Plan(IQueryCollection query, string? state)
    {
        var sourceState = state is "asr-failed" or "no-suggestions" or "uncertain" or "edited"
            ? state : query["source"].ToString();
        var suggestions = new List<Suggestion>
        {
            new(1, SuggestionKind.RepeatedTake, R(48.2, 60.4), Decision.Removed, "You started the same sentence twice. Take 1 stops partway.")
            {
                Takes = [new(1, R(48.2, 52.9), "So the reason I'm making this video is, uh... let me start over."),
                         new(2, R(52.9, 60.4), "So the reason I'm making this video is that a lot of you asked.")],
                UsedTake = 2,
            },
            new(2, SuggestionKind.RepeatedTake, R(151.0, 163.4), Decision.Pending, "You said this sentence twice. The two takes do not say the same thing.")
            {
                Takes = [new(3, R(151.0, 156.8), "I stayed for three years and then I left."),
                         new(4, R(156.8, 163.4), "I stayed for four years and then I left.")],
                Flag = "Numbers differ: three, four",
            },
            new(3, SuggestionKind.QuietSection, R(245.2, 254.2), Decision.Pending, "9.0 s below −40 dBFS. Measured 04:04.9 to 04:14.5; 300 ms stays on each side."),
            new(4, SuggestionKind.QuietSection, R(478.0, 482.6), Decision.Kept, "4.6 s below −40 dBFS. Measured 07:57.7 to 08:02.9; 300 ms stays on each side."),
        };

        for (var i = 0; i < suggestions.Count; i++)
        {
            var suggestion = suggestions[i];
            var choice = query[$"d{suggestion.Number}"].ToString();
            suggestions[i] = choice.Length > 0 ? Decide(suggestion, choice)
                : state == "all-kept" ? Decide(suggestion, "kept")
                : state is "approved" or "stale" or "conflict" && suggestion.Decision == Decision.Pending
                    ? Decide(suggestion, suggestion.Kind == SuggestionKind.RepeatedTake ? "t4" : "removed")
                : query["fresh"] == "true" ? Decide(suggestion, "pending")
                : suggestion;
        }

        if (sourceState == "no-suggestions") suggestions.Clear();
        if (sourceState == "asr-failed") suggestions.RemoveAll(s => s.Kind != SuggestionKind.QuietSection);
        var choices = new List<KeyValuePair<string, string?>>(suggestions.Count + 2);
        if (sourceState is "asr-failed" or "no-suggestions" or "uncertain" or "edited")
            choices.Add(new("source", sourceState));
        var revision = state == "stale" || query["revision"] == "8" ? 8 : 7;
        if (revision == 8) choices.Add(new("revision", "8"));
        foreach (var s in suggestions)
            choices.Add(new($"d{s.Number}", s.Decision switch
            {
                Decision.Pending => "pending",
                Decision.Kept => "kept",
                _ => s.UsedTake is { } take ? $"t{take}" : "removed",
            }));
        var suffix = QueryString.Create(choices);
        if (state is "conflict" or "no-kept") choices.Add(new("state", state));
        var approval = state switch
        {
            "approved" when suggestions.All(s => s.Decision != Decision.Pending) => ApprovalState.Approved,
            "stale" => ApprovalState.Revoked,
            _ => ApprovalState.Draft,
        };

        return new ReviewScreen
        {
            Title = "Episode 12: Why I quit my job",
            Plan = revision,
            SourceMs = 552000,
            Approval = approval,
            ApprovedAt = approval != ApprovalState.Draft ? Day.AddHours(14).AddMinutes(5) : null,
            Digest = "sha-256 4f2a…9c1e",
            SourceHash = "sha-256 b81c…07d3",
            ExportName = "why-i-quit-my-job-rough-cut.mp4",
            TranscriptRevision = sourceState == "edited" ? 2 : 1,
            Transcript = sourceState == "asr-failed" ? TranscriptState.Failed : TranscriptState.Ready,
            Sections = [new("Opening", R(0, 140)), new("Main story", R(140, 400)), new("Closing", R(400, 552))],
            Suggestions = suggestions,
            Segments = sourceState == "asr-failed" ? [] : Segments(sourceState),
            State = state ?? sourceState,
            RevokedBecause = state == "stale" ? "Decision 03 changed after plan 7 was approved." : null,
            SourceHref = $"/preview/source{suffix}",
            PlanHref = $"/preview/plan{QueryString.Create(choices)}",
            ExportHref = $"/preview/export{suffix}",
            // 9:12 loop of the sample takes, so seeking anywhere in the sample timeline lands on footage.
            VideoUrl = "/media/sample/demo-source.mp4",
        };
    }

    static Suggestion Decide(Suggestion s, string d) => d switch
    {
        "pending" => s with { Decision = Decision.Pending, UsedTake = null },
        "kept" => s with { Decision = Decision.Kept, UsedTake = null },
        "removed" when s.Kind == SuggestionKind.QuietSection => s with { Decision = Decision.Removed },
        ['t', .. var n] when int.TryParse(n, out var take) && s.Takes.Any(t => t.Number == take) => s with { Decision = Decision.Removed, UsedTake = take },
        _ => s,
    };

    static TranscriptSegment[] Segments(string? state) =>
    [
        new(R(0, 9.5), "Hey, welcome back. Today is the video a lot of you asked for."),
        new(R(9.5, 48.2), "Before anything else: this is not advice. It is just what happened to me, and why it took me so long to talk about it."),
        new(R(48.2, 52.9), "So the reason I'm making this video is, uh... let me start over."),
        new(R(52.9, 60.4), "So the reason I'm making this video is that a lot of you asked."),
        new(R(60.4, 151.0), "I worked in a bank for most of my twenties. It was a good job, and I was good at it, which made leaving harder."),
        new(R(151.0, 156.8), "I stayed for three years and then I left."),
        new(R(156.8, 163.4), state == "edited" ? "I stayed for four years, and then I left." : "I stayed for four years and then I left.", Edited: state == "edited"),
        new(R(163.4, 245.2), "The day I handed in my notice, I went for a very long walk.", Uncertain: state == "uncertain"),
        new(R(254.2, 478.0), "The first six months were the hardest part. Nobody tells you how quiet the days get."),
        new(R(482.6, 552.0), "If you made it this far, tell me what you would have done."),
    ];

    public static ExportScreen Export(IQueryCollection query, string? state)
    {
        if (state is not ("ready" or "running" or "failed" or "interrupted" or "cancelled" or "stale" or "cleanup" or "deleted")) state = null;
        var plan = Plan(query, state is "stale" ? "stale" : state is null ? null : "approved");
        JobState render = state switch
        {
            "running" => JobState.Running,
            "failed" or "interrupted" => JobState.Failed,
            "cancelled" => JobState.Cancelled,
            null => JobState.Queued,
            _ => JobState.Succeeded,
        };
        return new ExportScreen
        {
            Plan = plan,
            Render = render,
            ProcessedMs = render == JobState.Running ? 252000 : plan.RuntimeMs,
            Stage = render == JobState.Running ? "Rendering kept ranges" : null,
            State = state,
            Files = render == JobState.Succeeded
                ? [new("why-i-quit-my-job-rough-cut.mp4", "video", "212 MB", $"MP4, {Timeline.Format(plan.RuntimeMs)}."),
                   new("manifest.json", "map", "6 KB", $"Source-to-output map for sample plan {plan.Plan}."),
                   new("transcript.txt", "text", "9 KB", "Example transcript, if available."),
                   new("edit-summary.txt", "text", "2 KB", $"{Timeline.Seconds(plan.SourceMs - plan.RuntimeMs)} removed. The original is unchanged.")]
                : [],
            Jobs =
            [
                new("Render plan 7", render, render switch
                {
                    JobState.Running => $"Started 14:08. {Timeline.Format(252000)} of {Timeline.Format(plan.RuntimeMs)} processed.",
                    JobState.Failed when state == "interrupted" => "Interrupted when Cutlist stopped at 14:11. Retry starts a new attempt.",
                    JobState.Failed => "Output did not pass validation: duration differs from the approved plan.",
                    JobState.Cancelled => "Cancelled at 14:10. Partial files were removed.",
                    JobState.Queued => "Waiting for approval.",
                    _ => "Finished 14:13. Output decoded and matched plan 7.",
                }, Day.AddHours(14).AddMinutes(8)),
                new("Render plan 6", JobState.Cancelled, "Cancelled at 13:52 after plan 6 was revoked.", Day.AddHours(13).AddMinutes(50)),
                new("Find suggestions", JobState.Succeeded, "2 repeated takes and 2 quiet sections.", Day.AddHours(13).AddMinutes(21)),
                new("Transcribe source", JobState.Succeeded, "whisper.cpp 1.7.4, base.en model. Transcript revision 1.", Day.AddHours(13).AddMinutes(12)),
            ],
        };
    }

    public static SetupScreen Setup(string? state) => new()
    {
        State = state,
        ManualMode = state == "manual",
        Owner = "Sam",
        Tools =
        [
            new("FFmpeg", "Cuts and renders video", state == "missing" ? ToolState.Missing : state == "unsupported" ? ToolState.Unsupported : ToolState.Ready,
                state switch
                {
                    "missing" => "Not found on this computer.",
                    "unsupported" => "Version 4.4 found. Cutlist needs FFmpeg 6.0 or later.",
                    _ => "Version 7.1, with FFprobe 7.1.",
                }),
            new("whisper.cpp", "Writes the transcript", state == "manual" ? ToolState.Missing : ToolState.Ready,
                state == "manual" ? "Not installed. Transcription is off; manual review still works." : "Version 1.7.4."),
            new("Speech model", "base.en, 142 MB", state is "no-model" or "manual" ? ToolState.Missing : ToolState.Ready,
                state is "no-model" or "manual" ? "Not downloaded. Downloading is a one-time setup step." : "Downloaded 22 Nov, checksum verified."),
        ],
    };
}
