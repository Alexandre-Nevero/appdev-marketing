using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// 2026-12 backend audit, issue 5: a check and the write it allows must be one step. Each test pauses one request
// right after it read what it checks, lets a second request try the same thing, then lets the first one finish.
// Fixed, the second request waits for the first one's write lock and then sees its result.
public sealed class AtomicityTests : IAsyncLifetime
{
    const string Password = "Correct-horse-9";
    const string QueueFull = "Processing queue is full. Wait or cancel a job.";

    readonly TestApp app = new(services =>
    {
        services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker)));
        services.Configure<LocalToolsOptions>(tools => tools.FfprobePath = TestTools.Ffprobe());
    });
    string owner = "";
    Guid project;

    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync("owner", Password);
        project = Guid.NewGuid();
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "lesson.mp4", Sha256 = new string('a', 64), DurationMs = 6000 });
            db.SaveChanges();
        });
    }

    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    // After the first read whose SQL mentions `table`, starts `rival` and gives it time to finish before the paused
    // request goes on. A rival that has to wait for the paused request's lock does not finish in that time.
    sealed class RivalAfterRead(string table, Func<Task> rival) : DbCommandInterceptor
    {
        public Task? Rival { get; private set; }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (Fires(command)) await Task.WhenAny(Rival!, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken));
            return result;
        }

        // Some checks read synchronously (for example Identity's Users.Any()).
        public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
        {
            if (Fires(command)) Task.WhenAny(Rival!, Task.Delay(TimeSpan.FromSeconds(2))).GetAwaiter().GetResult();
            return result;
        }

        bool Fires(DbCommand command)
        {
            if (Rival is not null || !command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                || !command.CommandText.Contains(table)) return false;
            Rival = Task.Run(rival);
            return true;
        }
    }

    RoughCutDb Paused(RivalAfterRead rival) => new(new DbContextOptionsBuilder<RoughCutDb>()
        .UseSqlite($"Data Source={Path.Combine(app.Root, "roughcut.db")}")
        .AddInterceptors(new SqliteBusyTimeout(), rival)
        .Options);

    async Task<T> Use<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider);
    }

    [Fact]
    public async Task Two_submits_racing_for_the_last_queue_place_cannot_both_get_it()
    {
        app.WithDb(db =>
        {
            for (var i = 0; i < JobQueue.MaxQueuedPerOwner - 1; i++)
                db.Jobs.Add(new JobRecord { ProjectId = project, OwnerId = owner, Type = JobType.Analyze, RequestKey = $"earlier-{i}" });
            db.SaveChanges();
        });
        SubmitResult? second = null;
        var rival = new RivalAfterRead("COUNT", async () =>
            second = await Use(s => s.GetRequiredService<JobQueue>().SubmitAsync(owner, project, JobType.Analyze, "second")));

        SubmitResult first;
        await using (var db = Paused(rival)) first = await new JobQueue(db).SubmitAsync(owner, project, JobType.Analyze, "first");
        await rival.Rival!;

        app.WithDb(db => Assert.Equal(JobQueue.MaxQueuedPerOwner, db.Jobs.Count(j => j.State == JobState.Queued)));
        Assert.Null(first.Error);
        Assert.Equal(QueueFull, second!.Error);
    }

    [Fact]
    public async Task Two_overlapping_sections_confirmed_at_once_cannot_both_be_saved()
    {
        SectionResult? second = null;
        var rival = new RivalAfterRead("ConfirmedTake", async () => second = await Use(s => s.GetRequiredService<SectionService>()
            .ConfirmAsync(owner, project, [new PlanRange(500, 1500), new PlanRange(4500, 5500)])));

        SectionResult first;
        await using (var db = Paused(rival))
            first = await new SectionService(db).ConfirmAsync(owner, project, [new PlanRange(0, 1000), new PlanRange(4000, 5000)]);
        await rival.Rival!;

        app.WithDb(db => Assert.Single(db.Sections));
        Assert.Null(first.Error);
        Assert.NotNull(second!.Error);
    }

    // 2026-12 final review, finding 4: a decision checks its suggestion is current, and a correction supersedes the
    // repeat suggestions that compared the old words. Without one write lock around each, a removal decided on a
    // pending suggestion a correction superseded meanwhile lands in the plan: a cut from a hidden suggestion, which
    // the page never shows and an ordinary restore cannot undo.
    [Fact]
    public async Task A_correction_racing_a_decision_never_leaves_a_cut_from_a_hidden_suggestion()
    {
        var repeat = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "model.bin", Language = "en", Timing = "approximate",
                Lines = [new TranscriptLine { Index = 0, StartMs = 0, EndMs = 3000, Available = true, RawText = "Take one.", Text = "Take one." }],
            });
            db.AnalysisRuns.Add(new AnalysisRun
            {
                ProjectId = project, Number = 1, ThresholdDbfs = -40, MinimumMs = 1500, HandleMs = 300,
                Candidates =
                [
                    new Candidate
                    {
                        Id = repeat, ProjectId = project, Kind = CandidateKind.Repeat, EarlierTakeId = Guid.NewGuid(), LaterTakeId = Guid.NewGuid(),
                        EarlierStartMs = 0, EarlierEndMs = 1000, LaterStartMs = 2000, LaterEndMs = 3000,
                        Similarity = 0.9, EarlierText = "take one", LaterText = "take one",
                    },
                ],
            });
            db.SaveChanges();
        });
        CorrectionResult? correction = null;
        var rival = new RivalAfterRead("\"Candidates\"", async () => correction = await Use(s => s.GetRequiredService<TranscriptService>()
            .CorrectAsync(owner, project, 1, 0, "Take one, corrected.")));

        PlanResult decision;
        await using (var db = Paused(rival))
            decision = await new PlanService(db).DecideAsync(owner, project, 0, repeat, DecisionChoice.RemoveEarlierTake, false);
        await rival.Rival!;

        Assert.Null(correction!.Error);   // both requests are fine on their own; one waits for the other
        app.WithDb(db =>
        {
            Assert.True(db.Candidates.Single(c => c.Id == repeat).Superseded);
            var latest = db.PlanRevisions.Include(r => r.Decisions).Where(r => r.ProjectId == project)
                .OrderByDescending(r => r.Number).FirstOrDefault();
            Assert.DoesNotContain(latest?.Decisions ?? [], d => d.CandidateId == repeat);   // no cut from the hidden suggestion
        });
        var plan = await Use(s => s.GetRequiredService<PlanService>().CurrentAsync(owner, project));
        Assert.Empty(plan!.Removed);   // nothing removed
    }

    [Fact]
    public async Task Two_owner_bootstraps_at_once_create_one_owner()
    {
        app.WithDb(db =>
        {
            db.Projects.RemoveRange(db.Projects);
            db.Sources.RemoveRange(db.Sources);
            db.SaveChanges();
            db.Users.Remove(db.Users.Single());
            db.SaveChanges();
        });
        OwnerBootstrap.Result? second = null;
        var rival = new RivalAfterRead("AspNetUsers", async () =>
            second = await Use(s => s.GetRequiredService<OwnerBootstrap>().CreateAsync("rival", Password)));

        OwnerBootstrap.Result first;
        await using (var db = Paused(rival))
        {
            using var users = new UserManager<IdentityUser>(new UserStore<IdentityUser>(db), Options.Create(new IdentityOptions()),
                new PasswordHasher<IdentityUser>(), [], [new PasswordValidator<IdentityUser>()], new UpperInvariantLookupNormalizer(),
                new IdentityErrorDescriber(), null!, NullLogger<UserManager<IdentityUser>>.Instance);
            first = await new OwnerBootstrap(users, db).CreateAsync("first", Password);
        }
        await rival.Rival!;

        app.WithDb(db => Assert.Single(db.Users));
        Assert.True(first.Succeeded);
        Assert.False(second!.Succeeded);
    }

    // Issue 1: the worker can take the lead (and clean up) while this copy serves an upload. The import moves its
    // original into sources/ and then saves its project; cleanup must never see the folder without the record.
    [Fact]
    public async Task Cleanup_never_removes_an_original_an_import_is_saving()
    {
        ImportResult? imported = null;
        var rival = new RivalAfterRead("StoredPath", async () =>
        {
            await using var upload = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media", "valid.mp4"));
            imported = await Use(s => s.GetRequiredService<ImportService>().ImportAsync(owner, "Second", true, "valid.mp4", upload));
        });

        await using (var db = Paused(rival))
        {
            var storage = app.Services.GetRequiredService<PrivateStorage>();
            var active = app.Services.GetRequiredService<ActiveRuns>();
            var host = app.Services.GetRequiredService<ToolHost>();
            await new StartupCleanup(db, storage, new ProjectDeletion(db, storage, active, host), active, host).RunAsync();
        }
        await rival.Rival!;

        var id = Assert.IsType<Guid>(imported!.ProjectId);
        app.WithDb(db => Assert.True(File.Exists(db.Sources.Single(s => s.ProjectId == id).StoredPath)));
    }
}
