using System.Globalization;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Controllers;

// Maps the backend services' views onto the two review screens. Pure: no database and no request state.
public static class ReviewScreenBuilder
{
    // proposals: Review Source only. edit: the key of the proposal whose takes go into the manual section form.
    // focusAt: the start of the suggestion to show first, for example the one just confirmed.
    public static ReviewScreen Build(Project project, Source source, PlanView plan, TranscriptView transcript,
        IReadOnlyList<SectionView> sections, DateTime? approvedAtUtc, ProposalList? proposals = null, string? edit = null,
        int? focusAt = null)
    {
        proposals ??= ProposalList.None;
        var proposed = proposals.Proposals.Select(p => new ProposedRetake(p.Key,
            [.. p.Takes.Select((t, index) => new Take(index + 1, new((int)t.StartMs, (int)t.EndMs), t.Text))])).ToList();
        // Only a proposal still on the page is put in the form; anything else leaves the form empty.
        var editTakes = proposed.SingleOrDefault(p => p.Key == edit)?.Takes.Select(t => t.Range).ToList() ?? [];

        var suggestions = new List<Suggestion>();
        foreach (var candidate in plan.Candidates)
        {
            if (Map(candidate, suggestions.Count + 1, plan.Settings) is { } suggestion) suggestions.Add(suggestion);
        }

        // plan.Removed is the effective plan; whatever no suggestion removal covers was removed by hand.
        var decided = suggestions.SelectMany(s => s.RemovedRanges()).ToList();
        var manual = new List<TimeRange>();
        foreach (var range in plan.Removed) manual.AddRange(Uncovered(ToRange(range), decided));

        return new ReviewScreen
        {
            Title = project.Title,
            Plan = plan.Revision,
            SourceMs = (int)plan.SourceMs,
            Approval = plan.Approval,
            ApprovedAt = approvedAtUtc,
            Digest = plan.Digest,
            SourceHash = source.Sha256,
            ExportName = ExportService.VideoName,
            TranscriptRevision = transcript.Revision ?? 0,
            Transcript = transcript.State,
            Sections = MapSections(sections),
            Suggestions = suggestions,
            Segments = MapSegments(transcript.Lines),
            ProjectId = project.Id,
            ApprovalId = plan.ApprovalId,
            ManualRemoved = Timeline.Normalize(manual),
            HasHiddenRemovals = plan.HasHiddenRemovals,
            CanUndo = plan.CanUndo,
            CanRedo = plan.CanRedo,
            AnalysisNotes = plan.Notes,
            Analyzed = plan.Analyzed,
            SourceHref = $"/Projects/{project.Id}/Review",
            PlanHref = $"/Projects/{project.Id}/Plan",
            ExportHref = $"/Projects/{project.Id}/Export",
            VideoUrl = $"/Projects/{project.Id}/source",
            RevokedBecause = plan.Approval == ApprovalState.Revoked
                ? "The plan, transcript, or sections changed after the previous approval."
                : null,
            Proposals = proposed,
            ProposalRevision = proposals.TranscriptRevision,
            ProposalsConfirmable = proposals.Confirmable,
            EditTakes = editTakes,
            FocusAt = focusAt,
        };
    }

    static Suggestion? Map(CandidateView candidate, int number, DetectorSettings? settings)
    {
        var markedLater = candidate.Decision == DecisionChoice.Later;
        if (candidate.Kind is CandidateKind.Quiet or CandidateKind.Trim)
        {
            if ((candidate.Proposed ?? candidate.Measured) is not { } range) return null;
            var proposed = ToRange(range);
            var trim = candidate.Kind == CandidateKind.Trim;
            return new Suggestion(number, trim ? SuggestionKind.ExtraFootage : SuggestionKind.QuietSection, proposed,
                candidate.Decision switch
                {
                    null or DecisionChoice.Later => Decision.Pending,
                    DecisionChoice.Keep => Decision.Kept,
                    _ => Decision.Removed,
                }, trim ? TrimReason(proposed, candidate.Measured) : QuietReason(candidate, proposed, settings))
            {
                CandidateId = candidate.Id,
                FlagsAcknowledged = candidate.FlagsAcknowledged,
                Later = markedLater,
            };
        }

        if (candidate.Earlier is not { } earlier || candidate.Later is not { } later) return null;
        var (decision, usedTake) = candidate.Decision switch
        {
            DecisionChoice.Keep => (Decision.Kept, (int?)null),
            DecisionChoice.RemoveEarlierTake => (Decision.Removed, (int?)2),
            DecisionChoice.RemoveLaterTake => (Decision.Removed, (int?)1),
            _ => (Decision.Pending, (int?)null),
        };
        return new Suggestion(number, SuggestionKind.RepeatedTake,
            new((int)earlier.StartMs, (int)later.EndMs), decision, RepeatReason(candidate))
        {
            Takes = [new(1, ToRange(earlier), candidate.EarlierText), new(2, ToRange(later), candidate.LaterText)],
            UsedTake = usedTake,
            Flag = candidate.Flags.Count > 0 ? string.Join("; ", candidate.Flags) : null,
            CandidateId = candidate.Id,
            FlagsAcknowledged = candidate.FlagsAcknowledged,
            Later = markedLater,
        };
    }

    // Measured is the spoken part next to the trim: before it for a head trim, after it for a tail trim.
    static string TrimReason(TimeRange proposed, PlanRange? speech) => proposed.Start == 0
        ? $"Nothing is said in the first {Timeline.Seconds(proposed.End)}. Often this is you settling in or starting the camera."
        : $"Nothing is said in the last {Timeline.Seconds(proposed.Length)}. Often this is you reaching to stop the recording.";

    static IReadOnlyList<Section> MapSections(IReadOnlyList<SectionView> sections)
    {
        var withTakes = sections.Where(s => s.Takes.Count > 0).ToList();
        return [.. withTakes.Select((s, index) => new Section($"Section {index + 1}",
            new((int)s.Takes.Min(t => t.Range.StartMs), (int)s.Takes.Max(t => t.Range.EndMs)), s.Id))];
    }

    // Every line stays readable: a line with unusable times has no range, never an invented zero.
    static IReadOnlyList<TranscriptSegment> MapSegments(IReadOnlyList<TranscriptLine> lines) =>
        [.. lines.Select(l => l.StartMs is { } start && l.EndMs is { } end && end > start
            ? new TranscriptSegment(new((int)start, (int)end), l.Text, Uncertain: !l.Available,
                Edited: l.Edited, LineIndex: l.Index)
            : new TranscriptSegment(null, l.Text, Uncertain: true, Edited: l.Edited, LineIndex: l.Index))];

    // The parts of one removed range that no suggestion removal covers: the owner's own cuts.
    static IEnumerable<TimeRange> Uncovered(TimeRange range, IReadOnlyList<TimeRange> covered)
    {
        var at = range.Start;
        foreach (var other in covered.OrderBy(r => r.Start))
        {
            if (other.End <= at || other.Start >= range.End) continue;
            if (other.Start > at) yield return new TimeRange(at, Math.Min(other.Start, range.End));
            at = Math.Max(at, other.End);
            if (at >= range.End) yield break;
        }
        if (at < range.End) yield return new TimeRange(at, range.End);
    }

    static string QuietReason(CandidateView candidate, TimeRange proposed, DetectorSettings? settings)
    {
        if (settings is null)
            return $"This part of the recording is quiet ({Timeline.Seconds(proposed.Length)}). Listen to check that nothing important would come out.";
        var measured = candidate.Measured is { } range ? ToRange(range) : proposed;
        var threshold = settings.ThresholdDbfs.ToString("0.#", CultureInfo.InvariantCulture);
        return $"{Timeline.Seconds(proposed.Length)} below {threshold} dBFS. Measured {Timeline.Format(measured.Start)} to {Timeline.Format(measured.End)}; {settings.HandleMs} ms stays on each side.";
    }

    static string RepeatReason(CandidateView candidate) => candidate.Similarity is { } similarity
        ? $"{Math.Round(similarity * 100)}% of the words are shared. Similar wording does not mean they say the same thing."
        : "The two takes start with similar words. Similar wording does not mean they say the same thing.";

    static TimeRange ToRange(PlanRange range) => new((int)range.StartMs, (int)range.EndMs);
}
