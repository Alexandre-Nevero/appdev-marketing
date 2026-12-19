using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RoughCut.Web.Data;
using RoughCut.Web.Hosting;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// A tool's process ID means something only on the computer that runs it, so every tool record names that computer
// (Jobs.StuckProcessHost). This copy of the app plays "host-b" with a database and storage other computers share;
// "host-a" is another computer. The HTTP mode (loopback or cloud) says nothing about who else shares them, so the
// "...in_either_network_mode" tests use the app's own registered ToolHost in both modes. Disposable databases only.
[Category("RealMedia")]
public sealed class ToolHostTests
{
    const string ThisHost = "host-b";
    const string OtherHost = "host-a";

    const int NoSuchProcess = 2_000_000_001;   // a process ID no computer here is running

    readonly List<Process> spawned = [];
    readonly CapturedLogs logs = new();
    TestApp app = null!;
    string owner = "";
    Guid project;
    string work = "";

    static string[] Busy(int seconds) =>
        ["-hide_banner", "-loglevel", "error", "-re", "-f", "lavfi", "-i", "testsrc2=size=32x32:rate=5", "-t", $"{seconds}", "-f", "null", "-"];

    [SetUp]
    public Task InitializeAsync() => StartAsync(services => services.AddSingleton(new ToolHost(ThisHost)));

    // The app as configured, with its own ToolHost (this computer's name) and the given network mode.
    Task StartInNetworkModeAsync(bool loopbackOnly)
    {
        app.Dispose();
        return StartAsync(services => services.PostConfigure<NetworkOptions>(o => o.LoopbackOnly = loopbackOnly));
    }

    async Task StartAsync(Action<IServiceCollection> configure)
    {
        app = new TestApp(services =>
        {
            services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker)));
            services.AddSingleton<ILoggerProvider>(logs);
            configure(services);
        });
        await app.CreateOwnerAsync("owner", "Correct-horse-9");
        project = Guid.NewGuid();
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "lesson.mp4", Sha256 = new string('a', 64), DurationMs = 6000 });
            db.SaveChanges();
        });
    }

    [TearDown]
    public Task DisposeAsync()
    {
        foreach (var process in spawned)
        {
            try { process.Kill(entireProcessTree: true); process.WaitForExit(5_000); } catch (InvalidOperationException) { }
            process.Dispose();
        }
        app.Dispose();
        return Task.CompletedTask;
    }

    Process Start(int seconds)
    {
        var process = Process.Start(new ProcessStartInfo(TestTools.Ffmpeg(), Busy(seconds)) { UseShellExecute = false, CreateNoWindow = true })!;
        spawned.Add(process);
        return process;
    }

    // A process that has exited: its ID and start time, as a record would hold them.
    (int Pid, DateTime Started) Exited()
    {
        var process = Start(0);
        var tool = (process.Id, process.StartTime.ToUniversalTime());
        process.WaitForExit();
        return tool;
    }

    Guid AddJob(JobState state, string? host, int? pid, DateTime? started)
    {
        var job = new JobRecord
        {
            ProjectId = project, OwnerId = owner, Type = JobType.Transcribe, RequestKey = Guid.NewGuid().ToString(), State = state,
            Generation = 1, Attempts = 1, StuckProcessHost = host, StuckProcessId = pid, StuckProcessStartedAtUtc = started,
        };
        app.WithDb(db =>
        {
            db.Jobs.Add(job);
            db.SaveChanges();
        });
        work = Path.Combine(app.Root, "jobs", job.Id.ToString("N"));
        Directory.CreateDirectory(work);
        return job.Id;
    }

    JobRecord Load(Guid id)
    {
        JobRecord job = null!;
        app.WithDb(db => job = db.Jobs.AsNoTracking().Single(j => j.Id == id));
        return job;
    }

    async Task<T> AsHost<T>(string? name, Func<IServiceProvider, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        if (name is null) return await work(services);
        var other = new ToolHost(name);
        return await work(new Overriding(services, other));
    }

    // Resolves services as another computer would: same database and storage, a different ToolHost.
    sealed class Overriding(IServiceProvider inner, ToolHost host) : IServiceProvider
    {
        public object? GetService(Type type) =>
            type == typeof(ToolHost) ? host
            : type == typeof(JobRunner) || type == typeof(ProjectDeletion) || type == typeof(StartupCleanup)
                ? ActivatorUtilities.CreateInstance(this, type)
                : inner.GetService(type);
    }

    Task<DeletionResult> DeleteAsync(string? host = null) => AsHost(host, s =>
    {
        var deletion = s.GetRequiredService<ProjectDeletion>();
        deletion.WorkerGrace = TimeSpan.FromSeconds(1);
        return deletion.DeleteAsync(owner, project);
    });

    Task<bool> RecoverAndCleanAsync(string? host = null) => AsHost(host, async s =>
    {
        await s.GetRequiredService<JobRunner>().RecoverAsync();
        await s.GetRequiredService<StartupCleanup>().RunAsync();
        return true;
    });

    Task<JobClaim?> ClaimAsync(string? host = null) => AsHost(host, s => s.GetRequiredService<JobRunner>().ClaimNextAsync());

    Task<bool> RunNextAsync() => AsHost(null, s => s.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None));

    // A live process here (this test run): its ID and start time, as a record would hold them.
    static (int Pid, DateTime Started) Here()
    {
        using var self = Process.GetCurrentProcess();
        return (self.Id, self.StartTime.ToUniversalTime());
    }

    [Test]
    public void A_fresh_database_stores_the_computer_of_a_tool()
    {
        // Act
        var job = AddJob(JobState.Failed, OtherHost, 7, DateTime.UtcNow);

        // Assert
        Assert.That(Load(job).StuckProcessHost, Is.EqualTo(OtherHost));
    }

    // ---- two computers -------------------------------------------------------------------------------

    // host-a's tool cannot be looked up here: even with an ID that is not running here, it holds deletion, start-up
    // cleanup and recovery until host-a sees it exit and clears it. Then everything goes on.
    [Test]
    public async Task Another_computers_tool_holds_its_job_and_project_until_that_computer_releases_it()
    {
        var (pid, started) = Exited();   // not running on this computer, which proves nothing about host-a
        var job = AddJob(JobState.Running, OtherHost, pid, started);

        await RecoverAndCleanAsync();
        Assert.That(Directory.Exists(work), Is.True);                          // host-a's tool may still be writing there
        Assert.That(Load(job).StuckProcessHost, Is.EqualTo(OtherHost));          // never cleared from here
        Assert.That(Load(job).State, Is.EqualTo(JobState.Queued));               // the crashed run is fenced and requeued ...
        Assert.That(await ClaimAsync(), Is.Null);                              // ... but waits for host-a's tool
        Assert.That((await DeleteAsync()).State, Is.EqualTo(ProjectLifecycle.CleanupFailed));

        await RecoverAndCleanAsync(OtherHost);   // host-a sees its tool has exited: released, the deletion finishes
        app.WithDb(db =>
        {
            Assert.That(db.Projects.Any(p => p.Id == project), Is.False);   // the row itself is gone
            Assert.That(db.Jobs.Any(j => j.Id == job && j.StuckProcessId != null), Is.False);
        });
        Assert.That(Directory.Exists(work), Is.False);
    }

    // The same process ID (and start time) on two computers: host-b's own release never clears host-a's record,
    // and host-b's lookup of its own live process says nothing about host-a's.
    [Test]
    public async Task Colliding_process_ids_on_two_computers_are_never_confused()
    {
        var here = Start(60);
        var started = here.StartTime.ToUniversalTime();
        var job = AddJob(JobState.Queued, OtherHost, here.Id, started);
        app.WithDb(db => { using var tx = db.Database.BeginTransaction(); db.Jobs.Where(j => j.Id == job).ExecuteUpdate(s => s.SetProperty(j => j.Generation, 0).SetProperty(j => j.Attempts, 0)); tx.Commit(); });

        // host-a's record blocks even a claim here; host-b's live process with the same ID is not host-a's tool.
        Assert.That(await ClaimAsync(), Is.Null);
        here.Kill();
        here.WaitForExit();
        await RecoverAndCleanAsync();                                 // host-b: its process with that ID has exited
        Assert.That((Load(job).StuckProcessHost, Load(job).StuckProcessId), Is.EqualTo((OtherHost, here.Id)));
        Assert.That((await DeleteAsync()).State, Is.EqualTo(ProjectLifecycle.CleanupFailed));
    }

    // This computer's tool is released here as soon as it has exited: other computers waiting on it go on.
    [Test]
    public async Task This_computers_exited_tool_is_released_by_the_worker()
    {
        // Arrange
        var (pid, started) = Exited();
        var job = AddJob(JobState.Failed, ThisHost, pid, started);

        // Act
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<JobRunner>().RunNextAsync(CancellationToken.None);

        // Assert
        Assert.That(Load(job).StuckProcessId, Is.Null);
        Assert.That(Load(job).StuckProcessHost, Is.Null);
        Assert.That((await DeleteAsync(OtherHost)).State, Is.EqualTo(ProjectLifecycle.Deleted));   // another computer goes on
    }

    [Test]
    public async Task A_live_tool_on_this_computer_is_held_until_it_exits()
    {
        var tool = Start(60);
        var job = AddJob(JobState.Running, ThisHost, tool.Id, tool.StartTime.ToUniversalTime());

        await RecoverAndCleanAsync();
        Assert.That(app.Services.GetRequiredService<ActiveRuns>().Busy(job), Is.True);
        Assert.That((await DeleteAsync(OtherHost)).State, Is.EqualTo(ProjectLifecycle.CleanupFailed));

        tool.Kill();
        tool.WaitForExit();
        await RecoverAndCleanAsync();   // released, so the interrupted deletion finishes
        app.WithDb(db =>
        {
            Assert.That(db.Projects.Any(p => p.Id == project), Is.False);   // the row itself is gone
            Assert.That(db.Jobs.Any(j => j.Id == job && j.StuckProcessId != null), Is.False);
        });
    }

    // ---- records from before the computer was recorded -------------------------------------------------

    // An older record does not say which computer started its tool. A process here with the same ID and start time
    // proves nothing (another computer sharing this storage can have one too), and neither does a process the app may
    // not inspect. So it is never adopted or released on a guess, in either network mode: the operator is told how to
    // release it once they have made sure that tool is gone.
    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    [TestCase(false, true)]
    public async Task An_older_record_whose_computer_is_unknown_is_held_in_either_network_mode(bool loopbackOnly, bool colliding)
    {
        // Arrange
        await StartInNetworkModeAsync(loopbackOnly);
        var (pid, started) = colliding ? Here() : (NoSuchProcess, DateTime.UtcNow.AddMinutes(-5));
        var job = AddJob(JobState.Running, null, pid, started);

        // Act
        await RecoverAndCleanAsync();
        await RunNextAsync();

        // Assert
        Assert.That((Load(job).StuckProcessHost, Load(job).StuckProcessId), Is.EqualTo(((string?)null, pid)));   // not adopted, not released
        Assert.That(app.Services.GetRequiredService<ActiveRuns>().Busy(job), Is.False);
        Assert.That(Directory.Exists(work), Is.True);
        Assert.That(Load(job).State, Is.EqualTo(JobState.Queued));
        Assert.That(await ClaimAsync(), Is.Null);
        Assert.That((await DeleteAsync()).State, Is.EqualTo(ProjectLifecycle.CleanupFailed));
        Expect.Some(logs.Messages, m => m.Contains(job.ToString()) && m.Contains("an unrecorded computer")
                                            && m.Contains("StuckProcessHost, StuckProcessId and StuckProcessStartedAtUtc"));
    }

    // Two copies of the app can share one storage folder whatever their HTTP mode, so a record naming another computer,
    // even an old name of this one, is never this computer's to look up or release: not with an ID that is not running
    // here, and not with an ID (and start time) that names a live process here.
    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    [TestCase(false, true)]
    public async Task Another_named_computers_tool_is_held_in_either_network_mode(bool loopbackOnly, bool colliding)
    {
        // Arrange
        await StartInNetworkModeAsync(loopbackOnly);
        var (pid, started) = colliding ? Here() : (NoSuchProcess, DateTime.UtcNow.AddMinutes(-5));
        var job = AddJob(JobState.Running, OtherHost, pid, started);

        // Act
        await RecoverAndCleanAsync();
        await RunNextAsync();

        // Assert
        Assert.That((Load(job).StuckProcessHost, Load(job).StuckProcessId), Is.EqualTo((OtherHost, pid)));
        Assert.That(app.Services.GetRequiredService<ActiveRuns>().Busy(job), Is.False);
        Assert.That(Directory.Exists(work), Is.True);                          // host-a's tool may still be writing there
        Assert.That(Load(job).State, Is.EqualTo(JobState.Queued));
        Assert.That(await ClaimAsync(), Is.Null);
        Assert.That((await DeleteAsync()).State, Is.EqualTo(ProjectLifecycle.CleanupFailed));
        Expect.Some(logs.Messages, m => m.Contains(job.ToString()) && m.Contains(OtherHost));
    }

    // The single-computer case keeps working in both modes: this computer's own exited tool is released, and the job
    // and project go on.
    [TestCase(true)]
    [TestCase(false)]
    public async Task This_computers_exited_tool_is_released_in_either_network_mode(bool loopbackOnly)
    {
        // Arrange
        await StartInNetworkModeAsync(loopbackOnly);
        var job = AddJob(JobState.Failed, Environment.MachineName, NoSuchProcess, DateTime.UtcNow.AddMinutes(-5));

        // Act
        await RunNextAsync();

        // Assert
        Assert.That(Load(job).StuckProcessId, Is.Null);
        Assert.That(Load(job).StuckProcessHost, Is.Null);
        Assert.That((await DeleteAsync()).State, Is.EqualTo(ProjectLifecycle.Deleted));
    }

    [Test]
    public async Task Jobs_without_a_tool_are_unaffected()
    {
        // Arrange
        var job = AddJob(JobState.Queued, null, null, null);

        // Act and assert
        Assert.That((await ClaimAsync())!.JobId, Is.EqualTo(job));
    }

    // Formatted log messages, so a test can see the guidance an operator is given.
    sealed class CapturedLogs : ILoggerProvider, ILogger
    {
        readonly System.Collections.Concurrent.ConcurrentQueue<string> messages = new();
        public IEnumerable<string> Messages => messages;
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => messages.Enqueue(formatter(state, exception));
    }
}
