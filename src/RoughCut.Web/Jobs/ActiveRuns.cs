using System.Collections.Concurrent;

namespace RoughCut.Web.Jobs;

// Which jobs this process is running right now, and for which project. Deletion waits until a project has
// none, so no file is removed under a live tool (FRD §5.3: cleanup waits for worker termination).
// A stuck tool (alive after its kill) counts as running until that exact process really exits.
// In-process only: the single-instance lock guarantees no other process runs jobs.
public sealed class ActiveRuns
{
    sealed record StuckTool(Guid ProjectId, int ProcessId, DateTime? StartedAtUtc);

    readonly ConcurrentDictionary<Guid, Guid> runs = new();
    readonly ConcurrentDictionary<Guid, StuckTool> stuck = new();

    public void Start(Guid jobId, Guid projectId) => runs[jobId] = projectId;

    public void Finish(Guid jobId) => runs.TryRemove(jobId, out _);

    // Quarantine: the job stays busy until its tool is gone.
    public void Stuck(Guid jobId, Guid projectId, int processId, DateTime? startedAtUtc) =>
        stuck[jobId] = new StuckTool(projectId, processId, startedAtUtc);

    // True while any quarantined tool still runs: no other heavy job may start beside it (Q:jobs).
    public bool AnyStuck() => LiveStuck().Any();

    public bool Busy(Guid jobId) => runs.ContainsKey(jobId) || LiveStuck().Any(s => s.Key == jobId);

    public IReadOnlyList<Guid> ForProject(Guid projectId) =>
        [.. runs.Where(r => r.Value == projectId).Select(r => r.Key)
            .Concat(LiveStuck().Where(s => s.Value.ProjectId == projectId).Select(s => s.Key))];

    // Stuck tools that are still alive; ones that have exited are released here.
    IEnumerable<KeyValuePair<Guid, StuckTool>> LiveStuck()
    {
        foreach (var entry in stuck.ToArray())
        {
            if (StuckProcess.IsAlive(entry.Value.ProcessId, entry.Value.StartedAtUtc)) yield return entry;
            else stuck.TryRemove(entry.Key, out _);
        }
    }
}
