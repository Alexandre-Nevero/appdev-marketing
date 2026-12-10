using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// F-002 end to end with the real FFmpeg, whisper.cpp and model: US-002, US-003, TC-002.
[Trait("Category", "RealMedia")]
public sealed class TranscriptionTests : IAsyncLifetime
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

    [Fact]
    public async Task Speech_becomes_a_first_transcript_revision_with_source_times_and_provenance()
    {
        Assert.Equal(TranscriptState.Unavailable, (await Transcripts(t => t.CurrentAsync(owner, project)))!.State);

        var job = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;
        var finished = await UntilFinished(job.Id);
        Assert.True(finished.State == JobState.Succeeded, $"{finished.State}: {finished.Error}\n{finished.Log}");

        var view = (await Transcripts(t => t.CurrentAsync(owner, project)))!;
        Assert.Equal((TranscriptState.Ready, 1), (view.State, view.Revision));
        Assert.True(view.Lines.Count >= 3, $"only {view.Lines.Count} lines");
        Assert.All(view.Lines, l =>
        {
            Assert.True(l.Available);
            Assert.InRange(l.StartMs!.Value, 0, 13_100);
            Assert.True(l.EndMs > l.StartMs && l.EndMs <= 13_100);
        });
        Assert.Equal(view.Lines.OrderBy(l => l.StartMs).Select(l => l.Index), view.Lines.Select(l => l.Index));
        Assert.Contains("recursion", string.Join(" ", view.Lines.Select(l => l.Text)), StringComparison.OrdinalIgnoreCase);
        Assert.All(view.Lines, l => Assert.NotNull(l.LowConfidence));   // whisper's word scores were read for every line

        TranscriptRevision revision = null!;
        app.WithDb(db => revision = db.TranscriptRevisions.AsNoTracking().Single(r => r.ProjectId == project));
        Assert.Equal(("whisper.cpp", "ggml-base.bin", "en"), (revision.Tool, revision.Model, revision.Language));
        Assert.Matches(@"^\d+\.\d+", revision.ToolVersion);
        Assert.Equal(job.Id, revision.JobId);
    }

    [Fact]
    public async Task The_job_leaves_no_work_files_behind()
    {
        var job = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;
        await UntilFinished(job.Id);

        var storage = app.Services.GetRequiredService<PrivateStorage>();
        var jobs = Path.Combine(storage.Root, "jobs");
        Assert.True(!Directory.Exists(jobs) || Directory.GetFileSystemEntries(jobs).Length == 0);
    }

    [Fact]
    public async Task Asking_twice_for_the_same_transcript_returns_the_same_job()
    {
        var first = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;
        var second = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;

        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public async Task A_correction_is_a_new_revision_and_the_recognised_words_are_kept()
    {
        await UntilFinished((await Transcripts(t => t.RequestAsync(owner, project))).Job!.Id);
        var before = (await Transcripts(t => t.CurrentAsync(owner, project)))!;

        var corrected = await Transcripts(t => t.CorrectAsync(owner, project, expectedRevision: 1, lineIndex: 0, "Hello, this is take one."));

        Assert.Null(corrected.Error);
        Assert.Equal(2, corrected.Revision);
        var after = (await Transcripts(t => t.CurrentAsync(owner, project)))!;
        Assert.Equal((2, "Hello, this is take one.", true), (after.Revision, after.Lines[0].Text, after.Lines[0].Edited));
        Assert.Equal(before.Lines[0].RawText, after.Lines[0].RawText);              // what whisper heard is kept
        Assert.Equal(before.Lines.Select(l => l.LowConfidence), after.Lines.Select(l => l.LowConfidence));   // and how sure it was
        Assert.Equal((before.Lines[0].StartMs, before.Lines[0].EndMs), (after.Lines[0].StartMs, after.Lines[0].EndMs));
        Assert.Equal(before.Lines.Skip(1).Select(l => l.Text), after.Lines.Skip(1).Select(l => l.Text));
        Assert.All(after.Lines.Skip(1), l => Assert.False(l.Edited));
        Assert.Equal(2, Revisions());                                                // revision 1 still exists
    }

    [Fact]
    public async Task A_correction_made_from_an_older_revision_is_refused()
    {
        await UntilFinished((await Transcripts(t => t.RequestAsync(owner, project))).Job!.Id);
        await Transcripts(t => t.CorrectAsync(owner, project, 1, 0, "First fix."));

        var stale = await Transcripts(t => t.CorrectAsync(owner, project, expectedRevision: 1, lineIndex: 1, "Second fix."));

        Assert.Equal("This project changed. Review the current version.", stale.Error);   // ERR-005
        Assert.Equal(2, Revisions());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_correction_is_refused(string text)
    {
        await UntilFinished((await Transcripts(t => t.RequestAsync(owner, project))).Job!.Id);

        var result = await Transcripts(t => t.CorrectAsync(owner, project, 1, 0, text));

        Assert.Equal("Check the highlighted fields or time ranges.", result.Error);   // ERR-001
        Assert.Equal(1, Revisions());
    }

    [Fact]
    public async Task Someone_else_cannot_request_read_or_correct_the_transcript()
    {
        Assert.Equal("Sign in or open a project you own.", (await Transcripts(t => t.RequestAsync("someone-else", project))).Error);
        Assert.Null(await Transcripts(t => t.CurrentAsync("someone-else", project)));
        Assert.Equal("Sign in or open a project you own.", (await Transcripts(t => t.CorrectAsync("someone-else", project, 1, 0, "x"))).Error);
    }

    [Fact]
    public async Task Cancelling_during_transcription_stops_it_and_keeps_no_transcript()
    {
        var job = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;
        while (Job(job.Id).State == JobState.Queued) await Task.Delay(20);

        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<JobQueue>().CancelAsync(owner, job.Id);

        Assert.Equal(JobState.Cancelled, (await UntilFinished(job.Id)).State);
        Assert.Equal(0, Revisions());
        Assert.Equal(TranscriptState.Unavailable, (await Transcripts(t => t.CurrentAsync(owner, project)))!.State);
    }
}

// BR-005: missing ASR reduces automation but never blocks manual review. Needs FFmpeg and ffprobe only, never
// whisper-cli or a model, so it proves the fallback on a computer that has neither.
[Trait("Category", "RealMedia")]
public sealed class TranscriptionWithoutWhisperTests : IAsyncLifetime
{
    TestApp app = null!;
    string owner = "";
    Guid project;

    public async Task InitializeAsync()
    {
        app = TranscriptionTests.WithTools(whisper: false);
        (owner, project) = await TranscriptionTests.ImportSpeechAsync(app);
    }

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

    [Fact]
    public async Task Without_whisper_the_job_fails_safely_and_manual_review_remains()
    {
        var job = (await Transcripts(t => t.RequestAsync(owner, project))).Job!;

        var failed = await TranscriptionTests.UntilFinished(app, job.Id);
        Assert.Equal(JobState.Failed, failed.State);
        Assert.Equal("A local processing dependency is unavailable. Check setup.", failed.Error);   // ERR-006
        var view = (await Transcripts(t => t.CurrentAsync(owner, project)))!;
        Assert.Equal(TranscriptState.Failed, view.State);
        Assert.Empty(view.Lines);
        var revisions = -1;
        app.WithDb(db => revisions = db.TranscriptRevisions.Count(r => r.ProjectId == project));
        Assert.Equal(0, revisions);
    }
}
