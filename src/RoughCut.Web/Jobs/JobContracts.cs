using RoughCut.Web.Data;

namespace RoughCut.Web.Jobs;

// The kinds of long-running work (F-001 normalize, F-002 transcription, F-003 analysis, F-006 render).
public enum JobType { Normalize, Transcribe, Analyze, Render }

// Result of a submit: the job (new or the existing duplicate), or a safe error message.
public sealed record SubmitResult(JobRecord? Job, string? Error);

// What a handler gets for one run of one job.
public sealed record JobRun(Guid JobId, Guid ProjectId, int Generation, CappedLog Log, Func<string, long?, Task> Report)
{
    // Real progress only: a stage name and, when the tool says so, how much source time is processed.
    public Task ReportAsync(string stage, long? processedMs = null) => Report(stage, processedMs);

    // Pass to ToolProcess.RunAsync: records the run's live tool on its job row (FRD §5.3).
    public ToolWatch? Tools { get; init; }
}

// Records which tool process a job is running on its job row (StuckProcessId and StuckProcessStartedAtUtc), from
// the moment it starts until its exit is observed. Every copy of the app reads the database: deletion waits for the
// tool, and after a crash the copy that takes over holds the job while the tool left behind still runs. A tool that
// does not exit after its kill stays recorded, which is the quarantine.
public sealed class ToolWatch(Func<int, DateTime, Task> started, Func<int, Task> exited)
{
    public Task StartedAsync(int processId, DateTime startedAtUtc) => started(processId, startedAtUtc);
    public Task ExitedAsync(int processId) => exited(processId);
}

// How a run ended. Retryable failures (an interruption) may be retried once; invalid input never is.
// Publish adds the run's results (for example a transcript). The runner calls it only while saving the job
// as succeeded, in one concurrency-checked save, so a cancelled or fenced run can never leave results behind.
// Discard removes staged files (for example a rendered video) when the result is not published after all.
public sealed record JobOutcome(bool Succeeded, string? Error, bool Retryable,
    Func<ApplicationDbContext, Task>? Publish = null, Func<Task>? Discard = null)
{
    public static JobOutcome Success(Func<ApplicationDbContext, Task>? publish = null, Func<Task>? discard = null) =>
        new(true, null, false, publish, discard);
    public static JobOutcome Failure(string error, bool retryable) => new(false, error, retryable);
}

// Does the actual work for one job type, for example running whisper-cli or FFmpeg.
// Must stop promptly when the cancellation token fires.
public interface IJobHandler
{
    JobType Type { get; }
    Task<JobOutcome> RunAsync(JobRun run, CancellationToken cancellation);
}

// The run a worker was handed: which job, and the generation it must still hold to publish.
public sealed record JobClaim(Guid JobId, int Generation);

// Thrown by a Publish step that finds its result is no longer valid (for example a revoked approval).
// The job fails with this safe message and nothing of the run is saved.
public sealed class PublishRefusedException(string error) : Exception(error);
