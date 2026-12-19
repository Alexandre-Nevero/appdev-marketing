using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// FRD §5.3: "verify process termination, otherwise quarantine the job". A tool that is still alive after
// its kill counts as running until it really exits: no new job starts, deletion waits, its folder stays.
// A real ffmpeg process stands in for the stuck tool; each test stops it at the end.
[Category("RealMedia")]
public sealed class QuarantineTests : IDisposable
{
    const string DidNotFinish = "Processing did not finish. No new completed export is available.";

    readonly TestHandler handler = new(JobType.Transcribe);
    readonly JobTestBed bed;
    readonly List<Process> started = [];

    public QuarantineTests() => bed = new JobTestBed(handler);

    public void Dispose()
    {
        foreach (var process in started)
        {
            try { process.Kill(entireProcessTree: true); process.WaitForExit(5_000); } catch (InvalidOperationException) { }
            process.Dispose();
        }
        bed.Dispose();
    }

    // Tiny frames read at real-time speed (-re): it runs until stopped without starving tests beside it.
    const string Idle = "testsrc2=size=32x32:rate=5";

    // A tool that runs until it is stopped.
    Process Endless()
    {
        var process = Process.Start(new ProcessStartInfo(TestTools.Ffmpeg(),
            ["-hide_banner", "-loglevel", "error", "-re", "-f", "lavfi", "-i", Idle, "-f", "null", "-"])
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
        })!;
        started.Add(process);
        return process;
    }

    static ToolStuckException StuckOf(Process process) => new(process.Id, process.StartTime.ToUniversalTime());

    static void Stop(Process process)
    {
        process.Kill(entireProcessTree: true);
        process.WaitForExit(5_000);
    }

    ActiveRuns Active => bed.Services.GetRequiredService<ActiveRuns>();

    Task<bool> RunNext() => bed.UseAsync(s => s.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None));

    // ---- noticing a stuck tool ----------------------------------------------------------------

    [Test]
    public async Task A_tool_still_alive_after_its_kill_is_reported_as_stuck_with_its_process()
    {
        // Arrange
        using var cancel = new CancellationTokenSource();
        int? pid = null;
        var running = ToolProcess.RunAsync(TestTools.Ffmpeg(),
            ["-hide_banner", "-re", "-f", "lavfi", "-i", Idle, "-f", "null", "-"],
            new CappedLog(), cancel.Token,
            started: id => { pid = id; started.Add(Process.GetProcessById(id)); },   // always stopped by Dispose
            kill: _ => { });                                                         // the kill has no effect
        await Task.Delay(1_000);

        // Act
        cancel.Cancel();
        var stuck = Assert.ThrowsAsync<ToolStuckException>(() => running);

        // Assert
        Assert.That(stuck.ProcessId, Is.EqualTo(pid));
        using var alive = Process.GetProcessById(stuck.ProcessId);
        Assert.That(alive.HasExited, Is.False);
        Assert.That(StuckProcess.IsAlive(stuck.ProcessId, stuck.StartedAtUtc), Is.True);
    }

    [Test]
    public void A_reused_process_ID_with_another_start_time_is_not_the_stuck_tool()
    {
        // Act
        var process = Endless();

        // Assert
        Assert.That(StuckProcess.IsAlive(process.Id, process.StartTime.ToUniversalTime()), Is.True);
        Assert.That(StuckProcess.IsAlive(process.Id, process.StartTime.ToUniversalTime().AddMinutes(-5)), Is.False);
        Stop(process);
        Assert.That(StuckProcess.IsAlive(process.Id, process.StartTime.ToUniversalTime()), Is.False);
    }

    // ---- quarantine ---------------------------------------------------------------------------

    [Test]
    public async Task A_stuck_job_is_recorded_and_holds_the_worker_until_its_tool_exits()
    {
        var tool = Endless();
        handler.Behaviour = (_, _) => throw StuckOf(tool);
        var stuckJob = (await bed.Submit(key: "one")).Job!;
        await RunNext();
        var next = (await bed.Submit(key: "two")).Job!;

        var record = bed.Load(stuckJob.Id);
        Assert.That(record.State, Is.EqualTo(JobState.Failed));
        Assert.That(record.Error, Is.EqualTo(DidNotFinish));
        Assert.That(record.StuckProcessId, Is.EqualTo(tool.Id));
        Assert.That(Active.ForProject(bed.Project), Does.Contain(stuckJob.Id));   // still counts as running

        handler.Behaviour = (_, _) => Task.FromResult(JobOutcome.Success());
        Assert.That(await RunNext(), Is.False);                                 // no second heavy job beside it
        Assert.That(bed.Load(next.Id).State, Is.EqualTo(JobState.Queued));

        Stop(tool);

        Assert.That(Active.ForProject(bed.Project), Is.Empty);
        Assert.That(await RunNext(), Is.True);
        Assert.That(bed.Load(next.Id).State, Is.EqualTo(JobState.Succeeded));
    }

    // A live stuck tool holds the worker, but not this computer's other tools that have exited: their records are
    // still cleared, so another computer waiting on them goes on.
    [Test]
    public async Task While_a_stuck_tool_holds_the_worker_this_computers_exited_tools_are_still_released()
    {
        var tool = Endless();
        handler.Behaviour = (_, _) => throw StuckOf(tool);
        await bed.Submit(key: "stuck");
        await RunNext();
        var exited = (await bed.Submit(key: "exited")).Job!;
        bed.WithDb(db =>
        {
            var job = db.Jobs.Single(j => j.Id == exited.Id);
            (job.State, job.StuckProcessHost, job.StuckProcessId, job.StuckProcessStartedAtUtc) =
                (JobState.Failed, Environment.MachineName, 2_000_000_001, DateTime.UtcNow.AddMinutes(-5));
            db.SaveChanges();
        });

        Assert.That(await RunNext(), Is.False);   // still no second heavy job beside the stuck tool

        Assert.That(bed.Load(exited.Id).StuckProcessId, Is.Null);
        Stop(tool);
    }

    [Test]
    public async Task After_a_restart_a_still_alive_stuck_tool_is_held_again_and_a_gone_one_is_cleared()
    {
        // Arrange
        var tool = Endless();
        var alive = (await bed.Submit(key: "alive")).Job!;
        var gone = (await bed.Submit(key: "gone")).Job!;
        bed.WithDb(db =>
        {
            foreach (var job in db.Jobs) job.State = JobState.Failed;
            var a = db.Jobs.Single(j => j.Id == alive.Id);
            (a.StuckProcessHost, a.StuckProcessId, a.StuckProcessStartedAtUtc) = (Environment.MachineName, tool.Id, tool.StartTime.ToUniversalTime());
            var g = db.Jobs.Single(j => j.Id == gone.Id);
            (g.StuckProcessHost, g.StuckProcessId, g.StuckProcessStartedAtUtc) = (Environment.MachineName, tool.Id, tool.StartTime.ToUniversalTime().AddMinutes(-5));
            db.SaveChanges();
        });

        // Act
        await bed.UseAsync(async s => { await s.GetRequiredService<JobRunner>().RecoverAsync(); return 0; });

        // Assert
        Assert.That(Active.ForProject(bed.Project), Is.EqualTo([alive.Id]));
        Assert.That(bed.Load(gone.Id).StuckProcessId, Is.Null);
        Assert.That(bed.Load(alive.Id).StuckProcessId, Is.Not.Null);
    }

    // ---- deletion and start-up cleanup wait for it --------------------------------------------

    [Test]
    public async Task Deletion_reports_cleanup_blocked_while_a_stuck_tool_lives_and_finishes_after()
    {
        // Arrange
        var tool = Endless();
        using var app = new TestApp(services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        string owner = "";
        var project = Guid.NewGuid();
        var job = Guid.NewGuid();
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "a.mp4", Sha256 = new string('a', 64) });
            db.Jobs.Add(new JobRecord { Id = job, ProjectId = project, OwnerId = owner, RequestKey = "k", State = JobState.Failed });
            db.SaveChanges();
        });
        app.Services.GetRequiredService<ActiveRuns>().Stuck(job, project, tool.Id, tool.StartTime.ToUniversalTime());

        // Act
        DeletionResult blocked;
        using (var scope = app.Services.CreateScope())
        {
            var deletion = scope.ServiceProvider.GetRequiredService<ProjectDeletion>();
            deletion.WorkerGrace = TimeSpan.FromMilliseconds(300);
            blocked = await deletion.DeleteAsync(owner, project);
        }
        Stop(tool);
        DeletionResult done;
        using (var scope = app.Services.CreateScope())
            done = await scope.ServiceProvider.GetRequiredService<ProjectDeletion>().DeleteAsync(owner, project);

        // Assert
        Assert.That(blocked.State, Is.EqualTo(ProjectLifecycle.CleanupFailed));
        Assert.That(done.State, Is.EqualTo(ProjectLifecycle.Deleted));
    }

    [Test]
    public async Task Start_up_cleanup_leaves_the_work_folder_of_a_stuck_tool_alone()
    {
        // Arrange
        var tool = Endless();
        using var app = new TestApp(services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        var job = Guid.NewGuid();
        var busy = Path.Combine(app.Root, "jobs", job.ToString("N"));
        var leftover = Path.Combine(app.Root, "jobs", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(busy);
        Directory.CreateDirectory(leftover);
        app.Services.GetRequiredService<ActiveRuns>().Stuck(job, Guid.NewGuid(), tool.Id, tool.StartTime.ToUniversalTime());

        // Act
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<StartupCleanup>().RunAsync();

        // Assert
        Assert.That(Directory.Exists(busy), Is.True);
        Assert.That(Directory.Exists(leftover), Is.False);
    }
}
