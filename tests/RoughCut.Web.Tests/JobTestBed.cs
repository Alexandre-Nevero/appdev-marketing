using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// A real SQL Server test database plus the job services, with test handlers instead of real tools.
public sealed class JobTestBed : IDisposable
{
    readonly TestDb database = new();
    public string ConnectionString => database.ConnectionString;
    public ServiceProvider Services { get; }
    public Guid Project { get; private set; }
    public Guid OtherOwnersProject { get; private set; }

    public JobTestBed(params IJobHandler[] handlers)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => SqlServerStorage.Use(o, database.ConnectionString));
        services.AddScoped<JobQueue>();
        services.AddScoped<JobRunner>();
        services.AddSingleton<ActiveRuns>();
        services.AddSingleton(new ToolHost(Environment.MachineName));   // this computer, as the app records it
        foreach (var handler in handlers) services.AddSingleton(handler);
        Services = services.BuildServiceProvider();

        WithDb(db =>
        {
            db.Database.Migrate();
            db.Users.AddRange(
                new IdentityUser { Id = "owner-1", UserName = "one", NormalizedUserName = "ONE" },
                new IdentityUser { Id = "owner-2", UserName = "two", NormalizedUserName = "TWO" });
            db.SaveChanges();
            Project = AddProject(db, "owner-1");
            OtherOwnersProject = AddProject(db, "owner-2");
        });
    }

    static Guid AddProject(ApplicationDbContext db, string owner)
    {
        var project = new Project { OwnerId = owner, Title = "Lesson", State = SourceState.Ready };
        db.Projects.Add(project);
        db.SaveChanges();
        return project.Id;
    }

    public void WithDb(Action<ApplicationDbContext> work)
    {
        using var scope = Services.CreateScope();
        work(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    public T Use<T>(Func<IServiceProvider, T> work)
    {
        using var scope = Services.CreateScope();
        return work(scope.ServiceProvider);
    }

    public async Task<T> UseAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        return await work(scope.ServiceProvider);
    }

    public Task<SubmitResult> Submit(JobType type = JobType.Transcribe, string key = "transcript-v1", string owner = "owner-1", Guid? project = null) =>
        UseAsync(s => s.GetRequiredService<JobQueue>().SubmitAsync(owner, project ?? Project, type, key));

    public JobRecord Load(Guid id) => Use(s => s.GetRequiredService<ApplicationDbContext>().Jobs.AsNoTracking().Single(j => j.Id == id));

    public void Dispose()
    {
        Services.Dispose();
        database.Dispose();
    }
}

// A handler whose result each test decides, and which can wait until it is cancelled.
public sealed class TestHandler(JobType type = JobType.Transcribe) : IJobHandler
{
    public JobType Type => type;
    public Func<JobRun, CancellationToken, Task<JobOutcome>> Behaviour { get; set; } = (_, _) => Task.FromResult(JobOutcome.Success());
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Runs { get; private set; }

    public async Task<JobOutcome> RunAsync(JobRun run, CancellationToken cancellation)
    {
        Runs++;
        Started.TrySetResult();
        return await Behaviour(run, cancellation);
    }
}
