using RoughCut.Web.Data;

namespace RoughCut.Web.Jobs;

// The kinds of long-running work (F-002 transcription, F-003 analysis, F-006 render).
public enum JobType { Transcribe, Analyze, Render }

// Result of a submit: the job (new or the existing duplicate), or a safe error message.
public sealed record SubmitResult(JobRecord? Job, string? Error);

// What a handler gets for one run of one job.
public sealed record JobRun(Guid JobId, Guid ProjectId, int Generation, CappedLog Log, Func<string, long?, Task> Report)
{
    // Real progress only: a stage name and, when the tool says so, how much source time is processed.
    public Task ReportAsync(string stage, long? processedMs = null) => Report(stage, processedMs);
}

// How a run ended. Retryable failures (an interruption) may be retried once; invalid input never is.
// Publish adds the run's results (for example a transcript). The runner calls it only while saving the job
// as succeeded, in one concurrency-checked save, so a cancelled or fenced run can never leave results behind.
public sealed record JobOutcome(bool Succeeded, string? Error, bool Retryable, Func<RoughCutDb, Task>? Publish = null)
{
    public static JobOutcome Success(Func<RoughCutDb, Task>? publish = null) => new(true, null, false, publish);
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
