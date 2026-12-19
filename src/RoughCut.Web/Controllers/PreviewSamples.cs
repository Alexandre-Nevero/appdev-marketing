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
            new MediaFacts(TimeSpan.FromSeconds(587), "H.264", "AAC", 30, 1280, 720), ReviewUrl: "/preview/plan?d1=t2&d2=removed", Pending: 0),
    ];

    static TimeRange R(double from, double to) => new((int)Math.Round(from * 1000), (int)Math.Round(to * 1000));

    // The sample: one 1:09.8 Artemis II interview with one repeated take and one long quiet pause.
    // The nine landing clips, in transcript order. The earlier silence (05) has no separate decision.
    public static readonly (int Segment, string Slug, string Name, string Take)[] LandingClips =
    [
        (1, "01-take-1", "First crewed flight", "Take 1"),
        (2, "02-integrity", "Spacecraft Integrity", "Said once"),
        (3, "03-proximity-operations", "Leaving Earth orbit", "Said once"),
        (4, "04-flyby", "The lunar flyby", "Said once"),
        (6, "06-take-2", "First crewed flight", "Take 2"),
        (7, "07-checkouts", "Vehicle checkouts", "Said once"),
        (8, "08-lunar-science", "Lunar science", "Said once"),
        (9, "09-crew-science", "Mapping the Moon", "Said once"),
        (10, "10-pause", "The final pause", "Quiet section"),
    ];

    public static ReviewScreen Plan(IQueryCollection query, string? state)
    {
        var sourceState = state is "asr-failed" or "no-suggestions" or "uncertain" or "edited"
            ? state : query["source"].ToString();
        var suggestions = new List<Suggestion>
        {
            new(1, SuggestionKind.RepeatedTake, R(1.06, 42.58), Decision.Pending,
                "You said this sentence twice. The takes are not the same: take 2 leaves out the name Artemis II.")
            {
                Takes = [new(1, R(1.06, 4.86), "Artemis II is the first crewed flight of the Orion spacecraft."),
                         new(2, R(39.08, 42.58), "Of course, this is the first flight, the first crewed flight of the Orion spacecraft.")],
                Flag = "Take 2 leaves out the name Artemis II",
            },
            new(2, SuggestionKind.QuietSection, R(62.998, 69.495), Decision.Removed,
                "7.1 s below −40 dBFS. Measured 01:02.7 to 01:09.8; 300 ms stays on each side."),
        };

        for (var i = 0; i < suggestions.Count; i++)
        {
            var suggestion = suggestions[i];
            var choice = query[$"d{suggestion.Number}"].ToString();
            suggestions[i] = choice.Length > 0 ? Decide(suggestion, choice)
                : state == "all-kept" ? Decide(suggestion, "kept")
                : state is "approved" or "stale" or "conflict" && suggestion.Decision == Decision.Pending
                    ? Decide(suggestion, suggestion.Kind == SuggestionKind.RepeatedTake && suggestion.Takes.Count > 0 ? $"t{suggestion.Takes[^1].Number}" : "removed")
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
            choices.Add(new($"d{s.Number}", Choice(s)));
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
            Title = "Kelsey Young on Artemis II",
            Plan = revision,
            SourceMs = 69820,
            Approval = approval,
            ApprovedAt = approval != ApprovalState.Draft ? Day.AddHours(14).AddMinutes(5) : null,
            Digest = "sha-256 4f2a…9c1e",
            SourceHash = "sha-256 b81c…07d3",
            ExportName = "artemis-ii-sample-cut.mp4",
            TranscriptRevision = sourceState == "edited" ? 2 : 1,
            Transcript = sourceState == "asr-failed" ? TranscriptState.Failed : TranscriptState.Ready,
            Sections = [new("Artemis II", R(0, 69.82))],
            Suggestions = suggestions,
            Segments = sourceState == "asr-failed" ? [] : Segments(sourceState),
            State = state ?? sourceState,
            RevokedBecause = state == "stale" ? "Suggestion 2 changed after plan 7 was approved." : null,
            SourceHref = $"/preview/source{suffix}",
            PlanHref = $"/preview/plan{QueryString.Create(choices)}",
            ExportHref = $"/preview/export{suffix}",
            // The full sample recording, so every clip and pause plays from its real place.
            VideoUrl = "/media/sample/sample.mp4",
            PosterUrl = "/media/sample/sample.jpg",
            PeaksUrl = "/media/sample/sample.peaks.json",
        };
    }

    public static string Choice(Suggestion s) => s.Decision switch
    {
        Decision.Pending when s.Later => "later",
        Decision.Pending => "pending",
        Decision.Kept => "kept",
        _ => s.UsedTake is { } take ? $"t{take}" : "removed",
    };

    // Only completed edits with a removal have a separate file in the sample library.
    public static string? CutUrl(ReviewScreen plan)
    {
        if (plan.Pending != 0 || plan.Removed.Count == 0) return null;
        var key = string.Join("-", plan.Suggestions.OrderBy(s => s.Number).Select(s => $"d{s.Number}{Choice(s)}"));
        return $"/media/sample/cuts/cut-{key}.mp4";
    }

    // Compute the six playback choices from the same boundaries as the review screen.
    public static IEnumerable<(string Take, string Pause, ReviewScreen Plan)> ReelEdits(ReviewScreen sample)
    {
        foreach (var take in new[] { "kept", "t1", "t2" })
        foreach (var pause in new[] { "kept", "removed" })
            yield return (take, pause, sample with
            {
                Suggestions = [Decide(sample.Suggestions[0], take), Decide(sample.Suggestions[1], pause)],
            });
    }

    public static Suggestion Decide(Suggestion s, string d) => d switch
    {
        "pending" => s with { Decision = Decision.Pending, UsedTake = null, Later = false },
        "later" => s with { Decision = Decision.Pending, UsedTake = null, Later = true },
        "kept" => s with { Decision = Decision.Kept, UsedTake = null, Later = false },
        "removed" when s.IsRange => s with { Decision = Decision.Removed, Later = false },
        ['t', .. var n] when int.TryParse(n, out var take) && s.Takes.Any(t => t.Number == take) => s with { Decision = Decision.Removed, UsedTake = take, Later = false },
        _ => s,
    };

    static TranscriptSegment[] Segments(string? state) =>
    [
        new(R(1.06, 4.86), "Artemis II is the first crewed flight of the Orion spacecraft."),
        new(R(5.18, 14.32), state == "edited"
            ? "The Artemis II crew named their spacecraft Integrity."
            : "The Artemis II crew named their spacecraft Integrity, so the mission will have the Integrity spacecraft with four astronauts launching from the Kennedy Space Center in Florida.",
            Edited: state == "edited"),
        new(R(14.6, 23.04), "They'll do some proximity operations around the Earth, and then they'll perform a trans-lunar injection burn, which will send them on a couple-day journey to the Moon."),
        new(R(23.5, 30.7), "When they get to the Moon, they'll be performing a flyby around the lunar far side before returning back to Earth and splashing down off in the Pacific Ocean.",
            Uncertain: state == "uncertain"),
        new(R(30.7, 38.742), ""),
        new(R(39.08, 42.58), "Of course, this is the first flight, the first crewed flight of the Orion spacecraft."),
        new(R(42.86, 49.12), "So of course there are a lot of vehicle checkouts that the crew will be performing and that will set future missions up for success."),
        new(R(49.84, 53.74), "But we're also going to be doing lunar science on board the Orion vehicle."),
        new(R(54.2, 62.72), "The crew will be studying up on their lunar geography and then they'll ultimately be taking pictures and giving descriptions and annotating what they see in their time around the Moon."),
        new(R(62.72, 69.795), ""),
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
            ProcessedMs = render == JobState.Running ? plan.RuntimeMs / 2 : plan.RuntimeMs,
            Stage = render == JobState.Running ? "Rendering kept ranges" : null,
            State = state,
            Files = render == JobState.Succeeded
                ? [new(plan.ExportName ?? "sample-cut.mp4", "video", "MP4", $"{Timeline.Format(plan.RuntimeMs)}, made from the sample recording.")]
                : [],
            Jobs = [],
            SourceWidth = 960,
            SourceHeight = 540,
            Sizes = RoughCut.Web.Rendering.ExportService.SizesFor(540),
            Started = render != JobState.Queued,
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
