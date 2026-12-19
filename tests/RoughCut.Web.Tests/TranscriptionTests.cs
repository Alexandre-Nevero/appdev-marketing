using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// F-002 end to end with the real FFmpeg, whisper.cpp and model: US-002, US-003, TC-002.
[Category("RealMedia")]
public sealed class TranscriptionTests
{
    const string Email = "owner@example.com";
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    TestApp app = null!;
    string owner = "";
    Guid project;

    internal static TestApp WithTools(bool whisper = true) => new(services => services.Configure<LocalToolsOptions>(tools =>
    {
        tools.FfprobePath = TestTools.Ffprobe();
        tools.FfmpegPath = TestTools.Ffmpeg();
        tools.WhisperCliPath = whisper ? TestTools.Whisper() : null;
        tools.WhisperModelPath = whisper ? TestTools.WhisperModel() : null;
    }));

    [SetUp]
    public async Task InitializeAsync()
    {
        app = WithTools();
        (owner, project) = await ImportSpeechAsync(app);
    }

    // The owner and an imported speech recording, ready to transcribe.
    internal static async Task<(string Owner, Guid Project)> ImportSpeechAsync(TestApp app)
    {
        await app.CreateOwnerAsync(Email, "Correct-horse-9");
        var owner = "";
        app.WithDb(db => owner = db.Users.Single().Id);
        using var scope = app.Services.CreateScope();
        await using var upload = File.OpenRead(Path.Combine(Fixtures, "speech.mp4"));
        var result = await scope.ServiceProvider.GetRequiredService<ImportService>()
            .ImportAsync(owner, "Recursion lesson", true, "speech.mp4", upload);
        return (owner, result.ProjectId ?? throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Message))));
    }

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    async Task<T> Transcripts<T>(Func<TranscriptService, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<TranscriptService>());
    }

    JobRecord Job(Guid id) => Job(app, id);

    static JobRecord Job(TestApp app, Guid id)
    {
        JobRecord job = null!;
        app.WithDb(db => job = db.Jobs.AsNoTracking().Single(j => j.Id == id));
        return job;
    }

    Task<JobRecord> UntilFinished(Guid jobId) => UntilFinished(app, jobId);

    // The app's own background worker runs the job; wait until it is no longer queued or running.
    internal static async Task<JobRecord> UntilFinished(TestApp app, Guid jobId)
    {
        for (var i = 0; i < 900; i++)
        {
            var job = Job(app, jobId);
            if (job.State is not (JobState.Queued or JobState.Running or JobState.CancelRequested)) return job;
            await Task.Delay(100);
        }
        throw new TimeoutException("The transcription job did not finish within 90 seconds.");
    }

    int Revisions()
    {
        var count = 0;
        app.WithDb(db => count = db.TranscriptRevisions.Count(r => r.ProjectId == project));
        return count;
    }

    [Test]
    public async Task Speech_becomes_a_first_transcript_revision_with_source_times_and_provenance()
    {
        Assert.That((await Transcripts(t => t.CurrentAsync(owner, project)))!.State, Is.EqualTo(TranscriptState.Unavailable));

        var job = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;
        var finished = await UntilFinished(job.Id);
        Assert.That(finished.State == JobState.Succeeded, Is.True, $"{finished.State}: {finished.Error}\n{finished.Log}");

        var view = (await Transcripts(t => t.CurrentAsync(owner, project)))!;
        Assert.That((view.State, view.Revision), Is.EqualTo((TranscriptState.Ready, 1)));
        Assert.That(view.Lines.Count >= 3, Is.True, $"only {view.Lines.Count} lines");
        Expect.Each(view.Lines, l =>
        {
            Assert.That(l.Available, Is.True);
            Assert.That(l.StartMs!.Value, Is.InRange(0, 13_100));
            Assert.That(l.EndMs > l.StartMs && l.EndMs <= 13_100, Is.True);
        });
        Assert.That(view.Lines.Select(l => l.Index), Is.EqualTo(view.Lines.OrderBy(l => l.StartMs).Select(l => l.Index)));
        Assert.That(string.Join(" ", view.Lines.Select(l => l.Text)), Does.Contain("recursion").IgnoreCase);
        Expect.Each(view.Lines, l => Assert.That(l.LowConfidence, Is.Not.Null));   // whisper's word scores were read for every line

        TranscriptRevision revision = null!;
        app.WithDb(db => revision = db.TranscriptRevisions.AsNoTracking().Single(r => r.ProjectId == project));
        Assert.That((revision.Tool, revision.Model, revision.Language), Is.EqualTo(("whisper.cpp", "ggml-base.bin", "en")));
        Assert.That(revision.ToolVersion, Does.Match(@"^\d+\.\d+"));
        Assert.That(revision.JobId, Is.EqualTo(job.Id));
    }

    [Test]
    public async Task The_job_leaves_no_work_files_behind()
    {
        var job = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;
        await UntilFinished(job.Id);

        var storage = app.Services.GetRequiredService<PrivateStorage>();
        var jobs = Path.Combine(storage.Root, "jobs");
        Assert.That(!Directory.Exists(jobs) || Directory.GetFileSystemEntries(jobs).Length == 0, Is.True);
    }

    [Test]
    public async Task Asking_twice_for_the_same_transcript_returns_the_same_job()
    {
        var first = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;
        var second = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;

        Assert.That(second.Id, Is.EqualTo(first.Id));
    }

    [Test]
    public async Task A_correction_is_a_new_revision_and_the_recognised_words_are_kept()
    {
        // Arrange
        await UntilFinished((await Transcripts(t => t.RequestAsync(owner, project))).Job!.Id);
        var before = (await Transcripts(t => t.CurrentAsync(owner, project)))!;

        // Act
        var corrected = await Transcripts(t => t.CorrectAsync(owner, project, expectedRevision: 1, lineIndex: 0, "Hello, this is take one."));

        // Assert
        Assert.That(corrected.Error, Is.Null);
        Assert.That(corrected.Revision, Is.EqualTo(2));
        var after = (await Transcripts(t => t.CurrentAsync(owner, project)))!;
        Assert.That((after.Revision, after.Lines[0].Text, after.Lines[0].Edited), Is.EqualTo((2, "Hello, this is take one.", true)));
        Assert.That(after.Lines[0].RawText, Is.EqualTo(before.Lines[0].RawText));              // what whisper heard is kept
        Assert.That(after.Lines.Select(l => l.LowConfidence), Is.EqualTo(before.Lines.Select(l => l.LowConfidence)));   // and how sure it was
        Assert.That((after.Lines[0].StartMs, after.Lines[0].EndMs), Is.EqualTo((before.Lines[0].StartMs, before.Lines[0].EndMs)));
        Assert.That(after.Lines.Skip(1).Select(l => l.Text), Is.EqualTo(before.Lines.Skip(1).Select(l => l.Text)));
        Expect.Each(after.Lines.Skip(1), l => Assert.That(l.Edited, Is.False));
        Assert.That(Revisions(), Is.EqualTo(2));                                                // revision 1 still exists
    }

    [Test]
    public async Task A_correction_made_from_an_older_revision_is_refused()
    {
        // Arrange
        await UntilFinished((await Transcripts(t => t.RequestAsync(owner, project))).Job!.Id);
        await Transcripts(t => t.CorrectAsync(owner, project, 1, 0, "First fix."));

        // Act
        var stale = await Transcripts(t => t.CorrectAsync(owner, project, expectedRevision: 1, lineIndex: 1, "Second fix."));

        // Assert
        Assert.That(stale.Error, Is.EqualTo("This project changed. Review the current version."));   // ERR-005
        Assert.That(Revisions(), Is.EqualTo(2));
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task A_blank_correction_is_refused(string text)
    {
        // Arrange
        await UntilFinished((await Transcripts(t => t.RequestAsync(owner, project))).Job!.Id);

        // Act
        var result = await Transcripts(t => t.CorrectAsync(owner, project, 1, 0, text));

        // Assert
        Assert.That(result.Error, Is.EqualTo("Check the highlighted fields or time ranges."));   // ERR-001
        Assert.That(Revisions(), Is.EqualTo(1));
    }

    [Test]
    public async Task Someone_else_cannot_request_read_or_correct_the_transcript()
    {
        Assert.That((await Transcripts(t => t.RequestAsync("someone-else", project))).Error, Is.EqualTo("Sign in or open a project you own."));
        Assert.That(await Transcripts(t => t.CurrentAsync("someone-else", project)), Is.Null);
        Assert.That((await Transcripts(t => t.CorrectAsync("someone-else", project, 1, 0, "x"))).Error, Is.EqualTo("Sign in or open a project you own."));
    }

    [Test]
    public async Task Cancelling_during_transcription_stops_it_and_keeps_no_transcript()
    {
        // Arrange
        var job = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;
        while (Job(job.Id).State == JobState.Queued) await Task.Delay(20);

        // Act
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<JobQueue>().CancelAsync(owner, job.Id);

        // Assert
        Assert.That((await UntilFinished(job.Id)).State, Is.EqualTo(JobState.Cancelled));
        Assert.That(Revisions(), Is.EqualTo(0));
        Assert.That((await Transcripts(t => t.CurrentAsync(owner, project)))!.State, Is.EqualTo(TranscriptState.Unavailable));
    }
}

// BR-005: missing ASR reduces automation but never blocks manual review. Needs FFmpeg and ffprobe only, never
// whisper-cli or a model, so it proves the fallback on a computer that has neither.
[Category("RealMedia")]
public sealed class TranscriptionWithoutWhisperTests
{
    TestApp app = null!;
    string owner = "";
    Guid project;

    [SetUp]
    public async Task InitializeAsync()
    {
        app = TranscriptionTests.WithTools(whisper: false);
        (owner, project) = await TranscriptionTests.ImportSpeechAsync(app);
    }

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    async Task<T> Transcripts<T>(Func<TranscriptService, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<TranscriptService>());
    }

    [Test]
    public async Task Without_whisper_the_job_fails_safely_and_manual_review_remains()
    {
        var job = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;

        var failed = await TranscriptionTests.UntilFinished(app, job.Id);
        Assert.That(failed.State, Is.EqualTo(JobState.Failed));
        Assert.That(failed.Error, Is.EqualTo("A local processing dependency is unavailable. Check setup."));   // ERR-006
        var view = (await Transcripts(t => t.CurrentAsync(owner, project)))!;
        Assert.That(view.State, Is.EqualTo(TranscriptState.Failed));
        Assert.That(view.Lines, Is.Empty);
        var revisions = -1;
        app.WithDb(db => revisions = db.TranscriptRevisions.Count(r => r.ProjectId == project));
        Assert.That(revisions, Is.EqualTo(0));
    }
}
