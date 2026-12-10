using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Data;

// FRD §6.3 "Job/attempt" record. The state is saved before any tool starts (F-007).
public sealed class JobRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public required string OwnerId { get; set; }
    public JobType Type { get; set; }

    // Identity of the exact input (for example a transcript or approval revision).
    // Submitting the same input again returns this job instead of starting another (FRD §4).
    public required string RequestKey { get; set; }

    public JobState State { get; set; } = JobState.Queued;

    // Fencing: raised every time the job is handed to a run. A run holding an older number cannot publish.
    public int Generation { get; set; }
    public int Attempts { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? FinishedAtUtc { get; set; }

    // Real progress only: the current stage and processed source duration, if the tool reports it.
    public string? Stage { get; set; }
    public long? ProcessedMs { get; set; }

    public string? Error { get; set; }   // safe message for the creator, never a path or native trace
    public string? Log { get; set; }     // tool output, capped at 1 MiB (Q:jobs)

    // FRD §5.3 quarantine: a tool still alive after its kill. Identified by ID and start time, so a reused
    // process ID is never mistaken for it. Cleared once the process is gone.
    public int? StuckProcessId { get; set; }
    public DateTime? StuckProcessStartedAtUtc { get; set; }
    // The computer that runs that process (ToolHost.Name): a process ID means something only there. Null on records
    // saved before the computer was recorded.
    public string? StuckProcessHost { get; set; }

    public long Revision { get; set; }   // concurrency check: two runs can never both claim the job
}
