namespace RoughCut.Web.Data;

// FRD §6.3 "Section/take/candidate". A section groups takes the owner confirmed as attempts at the same
// passage. Takes are source ranges; a take belongs to exactly one section.
public sealed class TakeSection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    // Confirmed in one click from a transcript proposal (RetakeProposer), takes unchanged. The owner's confirmation is
    // the grouping evidence, so its takes are compared without the word-overlap threshold (FRD §6.1).
    public bool FromProposal { get; set; }
    public List<ConfirmedTake> Takes { get; set; } = [];
}

public sealed class ConfirmedTake
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SectionId { get; set; }
    public int Index { get; set; }
    public long StartMs { get; set; }
    public long EndMs { get; set; }
}

// One finished analysis: its settings, inputs and what it could not do. Candidates belong to one run;
// a newer run supersedes them instead of overwriting their history.
public sealed class AnalysisRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public int Number { get; set; }
    public Guid? JobId { get; set; }
    public double ThresholdDbfs { get; set; }
    public long MinimumMs { get; set; }
    public long HandleMs { get; set; }
    public int? TranscriptRevision { get; set; }   // null: no transcript, no repeated-take comparison
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<string> Notes { get; set; } = [];   // e.g. which detector failed or was skipped, and why
    public List<Candidate> Candidates { get; set; } = [];
}

// Quiet: a long low-volume span. Repeat: two takes of one passage. Trim: footage before the first or after the last
// spoken word (setting up, reaching for the camera), proposed as extra footage.
public enum CandidateKind { Quiet, Repeat, Trim }

// A pending suggestion. It never removes anything by itself (BR-001).
public sealed class Candidate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RunId { get; set; }
    public Guid ProjectId { get; set; }
    public CandidateKind Kind { get; set; }

    // Quiet: the measured run and the padded interior proposed for removal.
    public long? MeasuredStartMs { get; set; }
    public long? MeasuredEndMs { get; set; }
    public long? ProposedStartMs { get; set; }
    public long? ProposedEndMs { get; set; }

    // Repeat: two confirmed takes of one section, their literal transcript words and lexical overlap.
    public Guid? EarlierTakeId { get; set; }
    public Guid? LaterTakeId { get; set; }
    public long? EarlierStartMs { get; set; }
    public long? EarlierEndMs { get; set; }
    public long? LaterStartMs { get; set; }
    public long? LaterEndMs { get; set; }
    public double? Similarity { get; set; }
    public string? EarlierText { get; set; }
    public string? LaterText { get; set; }

    public List<string> Flags { get; set; } = [];   // hints such as "Numbers differ: three, four"
    public bool Superseded { get; set; }            // a newer run, transcript or section change replaced it
}

// How the owner decided one candidate (F-004). Keep keeps everything; the removes name exactly what goes.
// Later marks a suggestion to come back to: it removes nothing and still counts as undecided.
public enum DecisionChoice { Keep, Remove, RemoveEarlierTake, RemoveLaterTake, Later }

// A decision saved with a plan revision, so every revision says exactly what was decided.
public sealed class PlanDecision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RevisionId { get; set; }
    public Guid CandidateId { get; set; }
    public DecisionChoice Choice { get; set; }
    public long? RemovedStartMs { get; set; }   // the source range this decision removes, if any
    public long? RemovedEndMs { get; set; }
    public bool FlagsAcknowledged { get; set; }
}
