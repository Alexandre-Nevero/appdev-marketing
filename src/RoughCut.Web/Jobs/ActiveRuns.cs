using System.Collections.Concurrent;

namespace RoughCut.Web.Jobs;

// Which jobs this process is running right now, and for which project. Deletion waits until a project has
// none, so no file is removed under a live tool (FRD §5.3: cleanup waits for worker termination).
// In-process only: the single-instance lock guarantees no other process runs jobs.
public sealed class ActiveRuns
{
    readonly ConcurrentDictionary<Guid, Guid> runs = new();

    public void Start(Guid jobId, Guid projectId) => runs[jobId] = projectId;

    public void Finish(Guid jobId) => runs.TryRemove(jobId, out _);

    public IReadOnlyList<Guid> ForProject(Guid projectId) =>
        [.. runs.Where(r => r.Value == projectId).Select(r => r.Key)];
}
