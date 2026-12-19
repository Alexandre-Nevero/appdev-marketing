using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// 2026-12 backend audit, issue 9: the transcript records the model that really ran (FRD §5.1 "record the exact
// artifact and checksum"). The checksum comes from the model file itself, not from configuration, and a model that
// is not the configured one, or changed after the request, is never run. No tool is started in these tests: every
// refusal happens before anything is spawned, and the tool paths point at plain files.
public sealed class WhisperModelIdentityTests
{
    const string Unavailable = "A local processing dependency is unavailable. Check setup.";

    readonly string tools = Directory.CreateTempSubdirectory("roughcut-model-").FullName;
    readonly LocalToolsOptions options = new();
    TestApp app = null!;
    string owner = "";
    Guid project;
    string model = "";

    [SetUp]
    public async Task InitializeAsync()
    {
        model = Path.Combine(tools, "ggml-test.bin");
        File.WriteAllText(model, "model one");
        var notATool = Path.Combine(tools, "not-a-tool.txt");   // exists, so setup counts it, but must never be run
        File.WriteAllText(notATool, "plain text");
        (options.FfmpegPath, options.WhisperCliPath, options.WhisperModelPath) = (notATool, notATool, model);

        app = new TestApp(services =>
        {
            services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker)));
            services.Configure<LocalToolsOptions>(o =>
                (o.FfmpegPath, o.WhisperCliPath, o.WhisperModelPath, o.WhisperModelSha256) =
                (options.FfmpegPath, options.WhisperCliPath, options.WhisperModelPath, options.WhisperModelSha256));
        });
        await app.CreateOwnerAsync("owner", "Correct-horse-9");
        project = Guid.NewGuid();
        var original = Path.Combine(tools, "original.mp4");
        File.WriteAllText(original, "not really a video");
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "lesson.mp4", Sha256 = new string('a', 64), DurationMs = 6000, StoredPath = original });
            db.SaveChanges();
        });
    }

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        try { Directory.Delete(tools, recursive: true); } catch (IOException) { }
        return Task.CompletedTask;
    }

    static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    async Task<T> Use<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider);
    }

    Task<SubmitResult> Request() => Use(s => s.GetRequiredService<TranscriptService>().RequestAsync(owner, project));

    Task<JobOutcome> Run(Guid jobId) => Use(s =>
    {
        var handler = s.GetServices<IJobHandler>().OfType<TranscribeHandler>().Single();
        return handler.RunAsync(new JobRun(jobId, project, 1, new CappedLog(), (_, _) => Task.CompletedTask), CancellationToken.None);
    });

    [Test]
    public async Task The_request_names_the_model_file_by_its_actual_checksum()
    {
        // Act
        var job = (await Request()).Job!;

        // Assert
        Assert.That(job.RequestKey, Does.Contain(Sha("model one")));
    }

    [Test]
    public async Task A_model_that_is_not_the_configured_one_is_refused_before_anything_runs()
    {
        // Arrange
        options.WhisperModelSha256 = Sha("the model the owner set up");

        // Act
        var result = await Request();

        // Assert
        Assert.That(result.Error, Is.EqualTo(Unavailable));
        app.WithDb(db => Assert.That(db.Jobs, Is.Empty));
    }

    [Test]
    public async Task A_model_replaced_after_the_request_is_never_run()
    {
        // Arrange
        var job = (await Request()).Job!;
        File.WriteAllText(model, "model two");   // swapped while the job waited

        // Act
        var outcome = await Run(job.Id);

        // Assert
        Assert.That(outcome.Succeeded, Is.False);
        Assert.That(outcome.Error, Is.EqualTo(Unavailable));
    }

    // A job queued before this check existed named no model checksum. It is not refused as a setup problem; it runs
    // past the model check to the first tool start (here the stand-in tool, which is not a program, so starting fails).
    [Test]
    public async Task A_job_queued_by_an_older_version_passes_the_model_check()
    {
        var job = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.Jobs.Add(new JobRecord { Id = job, ProjectId = project, OwnerId = owner, Type = JobType.Transcribe,
                RequestKey = $"transcribe:{new string('a', 64)}:unrecorded-model:en" });
            db.SaveChanges();
        });

        Assert.ThrowsAsync<System.ComponentModel.Win32Exception>(() => Run(job));
    }

    [Test]
    public async Task A_new_model_file_gets_a_new_request_instead_of_the_old_transcript()
    {
        // Arrange
        var first = (await Request()).Job!;
        File.WriteAllText(model, "model two");
        File.SetLastWriteTimeUtc(model, DateTime.UtcNow.AddMinutes(1));

        // Act
        var second = (await Request()).Job!;

        // Assert
        Assert.That(second.RequestKey, Is.Not.EqualTo(first.RequestKey));
        Assert.That(second.RequestKey, Does.Contain(Sha("model two")));
    }
}
