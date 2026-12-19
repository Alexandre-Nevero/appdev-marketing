using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Tests;

// F-003 analysis job with the real FFmpeg: US-004, TC-003. quiet-gap.mp4 is silent from exactly 1 s to 4 s.
[Category("RealMedia")]
public sealed class AnalysisTests
{
    const string Changed = "This project changed. Review the current version.";
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");
    static readonly DetectorSettings Defaults = DetectorSettings.Default;

    TestApp app = null!;
    string owner = "";
    string root = "";
    Guid project;

    static PlanRange R(long start, long end) => new(start, end);

    static TestApp WithTools(bool worker = true) => new(services =>
    {
        services.Configure<LocalToolsOptions>(tools =>
        {
            tools.FfprobePath = TestTools.Ffprobe();
            tools.FfmpegPath = TestTools.Ffmpeg();
        });
        if (!worker) services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker)));
    });

    [SetUp]
    public Task InitializeAsync() => StartAsync(WithTools());

    async Task StartAsync(TestApp testApp)
    {
        app = testApp;
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        app.WithDb(db => owner = db.Users.Single().Id);
        using var scope = app.Services.CreateScope();
        root = scope.ServiceProvider.GetRequiredService<PrivateStorage>().Root;
        await using var upload = File.OpenRead(Path.Combine(Fixtures, "quiet-gap.mp4"));
        var result = await scope.ServiceProvider.GetRequiredService<ImportService>()
            .ImportAsync(owner, "Pause lesson", true, "quiet-gap.mp4", upload);
        project = result.ProjectId ?? throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Message)));
    }

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    async Task<T> Use<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider);
    }

    Task<PlanView> Current() => Use(async s => (await s.GetRequiredService<PlanService>().CurrentAsync(owner, project))!);

    async Task<JobRecord> AnalyseAsync(DetectorSettings settings)
    {
        var submitted = await Use(s => s.GetRequiredService<AnalysisService>().RequestAsync(owner, project, settings));
        Assert.That(submitted.Error, Is.Null);
        for (var i = 0; i < 900; i++)
        {
            JobRecord job = null!;
            app.WithDb(db => job = db.Jobs.AsNoTracking().Single(j => j.Id == submitted.Job!.Id));
            if (job.State is not (JobState.Queued or JobState.Running or JobState.CancelRequested)) return job;
            await Task.Delay(100);
        }
        throw new TimeoutException("The analysis job did not finish within 90 seconds.");
    }

    AnalysisRun LatestRun()
    {
        AnalysisRun run = null!;
        app.WithDb(db => run = db.AnalysisRuns.AsNoTracking().OrderByDescending(r => r.Number).First(r => r.ProjectId == project));
        return run;
    }

    // Takes 0-1 s and 4-5 s are two takes of one line, with different numbers in the later one.
    void SeedTranscriptAndSection(string later = "today we need four steps for this loop")
    {
        app.WithDb(db =>
        {
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "m", Language = "en", Timing = "approximate",
                Lines =
                [
                    new TranscriptLine { Index = 0, StartMs = 0, EndMs = 1000, Available = true, RawText = "x", Text = "today we need three steps for this loop" },
                    new TranscriptLine { Index = 1, StartMs = 4000, EndMs = 5000, Available = true, RawText = "y", Text = later },
                ],
            });
            db.Sections.Add(new TakeSection
            {
                ProjectId = project,
                Takes = [new ConfirmedTake { Index = 0, StartMs = 0, EndMs = 1000 }, new ConfirmedTake { Index = 1, StartMs = 4000, EndMs = 5000 }],
            });
            db.SaveChanges();
        });
    }

    [Test]
    public async Task The_measured_silence_is_proposed_without_its_handles_and_stays_pending()
    {
        // Act
        var job = await AnalyseAsync(Defaults);

        // Assert
        Assert.That(job.State == JobState.Succeeded, Is.True, $"{job.State}: {job.Error}\n{job.Log}");
        var plan = await Current();
        var quiet = Expect.Single(plan.Candidates);
        Assert.That(quiet.Kind, Is.EqualTo(CandidateKind.Quiet));
        Assert.That(quiet.Measured!.Value.StartMs, Is.InRange(970, 1030));   // AAC edges blur the exact boundary slightly
        Assert.That(quiet.Measured.Value.EndMs, Is.InRange(3970, 4030));
        Assert.That(quiet.Proposed!.Value.StartMs, Is.EqualTo(quiet.Measured.Value.StartMs + 300));
        Assert.That(quiet.Proposed.Value.EndMs, Is.EqualTo(quiet.Measured.Value.EndMs - 300));
        Assert.That(quiet.Decision, Is.Null);
        Assert.That(plan.Kept, Is.EqualTo([R(0, 6000)]));   // nothing is removed by analysis (BR-001)
        Assert.That(plan.Settings, Is.EqualTo(Defaults));
    }

    [Test]
    public async Task Without_a_transcript_repeated_takes_are_not_compared_and_it_says_so()
    {
        // Act
        await AnalyseAsync(Defaults);

        // Assert
        Expect.Some(LatestRun().Notes, n => n.StartsWith("No transcript"));
        Expect.None((await Current()).Candidates, c => c.Kind == CandidateKind.Repeat);
    }

    [Test]
    public async Task Similar_confirmed_takes_become_a_flagged_pending_pair()
    {
        SeedTranscriptAndSection();

        await AnalyseAsync(Defaults);

        var pair = Expect.Single((await Current()).Candidates, c => c.Kind == CandidateKind.Repeat);
        Assert.That(pair.Earlier, Is.EqualTo(R(0, 1000)));
        Assert.That(pair.Later, Is.EqualTo(R(4000, 5000)));
        Assert.That(pair.EarlierText, Is.EqualTo("today we need three steps for this loop"));
        Assert.That(pair.LaterText, Is.EqualTo("today we need four steps for this loop"));
        Assert.That(pair.Similarity!.Value, Is.EqualTo(1 - 1.0 / 8).Within(1e-6));   // one word of eight differs
        Assert.That(pair.Flags, Does.Contain("Numbers differ: three, four"));
        Assert.That(pair.Decision, Is.Null);
    }

    [Test]
    public async Task Dissimilar_takes_are_not_suggested()
    {
        // Arrange
        SeedTranscriptAndSection(later: "and that is how loops work");

        // Act
        await AnalyseAsync(Defaults);

        // Assert
        Expect.None((await Current()).Candidates, c => c.Kind == CandidateKind.Repeat);
    }

    [Test]
    public async Task No_suggestions_gives_an_all_kept_plan_and_an_explanation()
    {
        // Act
        await AnalyseAsync(new DetectorSettings(-40, 5000, 300));   // the 3 s gap is shorter than 5 s

        // Assert
        Assert.That((await Current()).Candidates, Is.Empty);
        Expect.Some(LatestRun().Notes, n => n.StartsWith("No suggestions"));
    }

    [Test]
    public async Task Running_again_supersedes_old_suggestions_and_their_decisions_stop_applying()
    {
        await AnalyseAsync(Defaults);
        var first = (await Current()).Candidates.Single();
        await Use(s => s.GetRequiredService<PlanService>().DecideAsync(owner, project, 0, first.Id, DecisionChoice.Remove, false));

        await AnalyseAsync(new DetectorSettings(-40, 1500, 400));

        var plan = await Current();
        var second = Expect.Single(plan.Candidates);
        Assert.That(second.Id, Is.Not.EqualTo(first.Id));
        Assert.That(second.Proposed!.Value.StartMs, Is.EqualTo(second.Measured!.Value.StartMs + 400));
        Assert.That(second.Decision, Is.Null);
        Assert.That(plan.Kept, Is.EqualTo([R(0, 6000)]));   // the old removal no longer applies: material is kept
        Assert.That(LatestRun().Number, Is.EqualTo(2));
    }

    [Test]
    public async Task Without_FFmpeg_the_low_volume_detector_fails_visibly_and_take_comparison_still_runs()
    {
        // Arrange
        app.Services.GetRequiredService<IOptions<LocalToolsOptions>>().Value.FfmpegPath = null;
        SeedTranscriptAndSection();

        // Act
        var job = await AnalyseAsync(Defaults);

        // Assert
        Assert.That(job.State, Is.EqualTo(JobState.Succeeded));
        Expect.Some(LatestRun().Notes, n => n.StartsWith("Low-volume detector did not run"));
        Expect.Single((await Current()).Candidates, c => c.Kind == CandidateKind.Repeat);
    }

    [Test]
    public async Task A_transcript_that_changes_during_analysis_stops_publication()
    {
        // Arrange
        app.Dispose();
        await StartAsync(WithTools(worker: false));
        SeedTranscriptAndSection();
        var job = (await Use(s => s.GetRequiredService<AnalysisService>().RequestAsync(owner, project, Defaults))).Job!;
        var handler = app.Services.GetServices<IJobHandler>().OfType<AnalysisHandler>().Single();
        var run = new JobRun(job.Id, project, 1, new CappedLog(), (stage, _) =>
        {
            if (stage == "Comparing takes")
                app.WithDb(db =>
                {
                    db.TranscriptRevisions.Add(new TranscriptRevision
                    {
                        ProjectId = project, Number = 2, Tool = "whisper.cpp", Model = "m", Language = "en", Timing = "approximate",
                    });
                    db.SaveChanges();
                });
            return Task.CompletedTask;
        });

        // Act
        var outcome = await handler.RunAsync(run, CancellationToken.None);

        // Assert
        Assert.That(outcome.Succeeded, Is.True);
        using var scope = app.Services.CreateScope();
        var refused = Assert.ThrowsAsync<PublishRefusedException>(() => outcome.Publish!(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()));
        Assert.That(refused.Message, Is.EqualTo(Changed));
    }

    [Test]
    public async Task Nothing_is_left_in_the_private_work_folder()
    {
        await AnalyseAsync(Defaults);

        var jobs = Path.Combine(root, "jobs");
        Assert.That(Directory.Exists(jobs) ? Directory.GetFileSystemEntries(jobs) : [], Is.Empty);
    }
}
