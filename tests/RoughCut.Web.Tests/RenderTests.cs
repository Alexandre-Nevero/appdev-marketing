using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// F-006 with the real FFmpeg on the 6-second sync-marker fixture: US-008, TC-006, Q:render.
// render-6s.mp4 flashes a white frame and starts a 1 kHz beep together at 0, 1, 2, 3, 4 and 5 s.
[Trait("Category", "RealMedia")]
public sealed class RenderTests : IAsyncLifetime
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    const string Changed = "This project changed. Review the current version.";
    const string NotYours = "Sign in or open a project you own.";
    const string Unavailable = "A local processing dependency is unavailable. Check setup.";
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    TestApp app = null!;
    string owner = "";
    string root = "";
    Guid project;

    static TestApp WithTools(bool ffmpeg = true) => new(services => services.Configure<LocalToolsOptions>(tools =>
    {
        tools.FfprobePath = TestTools.Ffprobe();
        tools.FfmpegPath = ffmpeg ? TestTools.Ffmpeg() : null;
    }));

    public Task InitializeAsync() => StartAsync(WithTools());

    async Task StartAsync(TestApp testApp)
    {
        app = testApp;
        await app.CreateOwnerAsync(Email, Password);
        app.WithDb(db => owner = db.Users.Single().Id);
        using var scope = app.Services.CreateScope();
        root = scope.ServiceProvider.GetRequiredService<PrivateStorage>().Root;
        await using var upload = File.OpenRead(Path.Combine(Fixtures, "render-6s.mp4"));
        var result = await scope.ServiceProvider.GetRequiredService<ImportService>()
            .ImportAsync(owner, "Sync lesson", true, "render-6s.mp4", upload);
        project = result.ProjectId ?? throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Message)));
    }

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

    Task<T> Plans<T>(Func<PlanService, Task<T>> work) => Use(s => work(s.GetRequiredService<PlanService>()));
    Task<T> Exports<T>(Func<ExportService, Task<T>> work) => Use(s => work(s.GetRequiredService<ExportService>()));

    // Cuts [1500,3500) like the FRD §6.1 fixture and approves it.
    async Task<Guid> ApproveFixtureCutAsync()
    {
        var plan = (await Plans(p => p.RemoveAsync(owner, project, 0, 1500, 3500))).Plan!;
        return (await Plans(p => p.ApproveAsync(owner, project, plan.Revision, plan.Digest, reviewed: true))).ApprovalId!.Value;
    }

    JobRecord Job(Guid id)
    {
        JobRecord job = null!;
        app.WithDb(db => job = db.Jobs.AsNoTracking().Single(j => j.Id == id));
        return job;
    }

    async Task<JobRecord> UntilFinished(Guid jobId)
    {
        for (var i = 0; i < 900; i++)
        {
            var job = Job(jobId);
            if (job.State is not (JobState.Queued or JobState.Running or JobState.CancelRequested)) return job;
            await Task.Delay(100);
        }
        throw new TimeoutException("The render job did not finish within 90 seconds.");
    }

    async Task<(JobRecord Job, ExportView Export)> RenderAsync()
    {
        var approval = await ApproveFixtureCutAsync();
        var submitted = await Exports(e => e.RequestAsync(owner, project, approval));
        Assert.Null(submitted.Error);
        var job = await UntilFinished(submitted.Job!.Id);
        Assert.True(job.State == JobState.Succeeded, $"{job.State}: {job.Error}\n{job.Log}");
        return (job, Assert.Single(await Exports(e => e.ListAsync(owner, project))));
    }

    async Task<string> FileAsync(Guid exportId, ExportFileKind kind)
    {
        var file = await Exports(e => e.FileAsync(owner, exportId, kind));
        Assert.Null(file.Error);
        return file.Path!;
    }

    // ---- the rough cut ------------------------------------------------------------------------

    [Fact]
    public async Task The_rough_cut_has_the_approved_length_one_H264_and_one_AAC_stream()
    {
        var (_, export) = await RenderAsync();
        var video = await FileAsync(export.Id, ExportFileKind.Video);

        var report = await Use(s => s.GetRequiredService<MediaProbe>().ProbeAsync(video));

        Assert.NotNull(report);
        Assert.InRange(report.DurationMs, 4000 - 34, 4000 + 34);   // within one frame at 30 fps
        Assert.Equal(["h264"], report.Streams.Where(s => s.Type == "video").Select(s => s.Codec));
        Assert.Equal(["aac"], report.Streams.Where(s => s.Type == "audio").Select(s => s.Codec));
        Assert.Equal(4000, export.OutputMs);
        Assert.Equal(1, export.PlanRevision);
        Assert.True(export.Current);
    }

    [Fact]
    public async Task Flashes_and_beeps_stay_together_within_50_ms_at_their_mapped_times()
    {
        var (_, export) = await RenderAsync();
        var video = await FileAsync(export.Id, ExportFileKind.Video);

        var flashes = await FlashOnsetsAsync(video);
        var beeps = await BeepOnsetsAsync(video);

        // Kept [0,1500) and [3500,6000): source markers 0, 1, 4, 5 s land at 0, 1, 2, 3 s.
        Assert.Equal(4, flashes.Count);
        Assert.Equal(4, beeps.Count);
        long[] expected = [0, 1000, 2000, 3000];
        for (var i = 0; i < 4; i++)
        {
            Assert.InRange(flashes[i], expected[i] - 34, expected[i] + 34);
            Assert.InRange(Math.Abs(flashes[i] - beeps[i]), 0, 50);
        }
    }

    // ---- the package --------------------------------------------------------------------------

    [Fact]
    public async Task The_package_holds_the_video_a_versioned_manifest_and_a_summary_and_says_no_transcript()
    {
        var (job, export) = await RenderAsync();
        using var zip = ZipFile.OpenRead(await FileAsync(export.Id, ExportFileKind.Package));

        Assert.Equal(["manifest.json", "rough-cut.mp4", "summary.txt"], zip.Entries.Select(e => e.FullName).Order());

        using var manifest = JsonDocument.Parse(zip.GetEntry("manifest.json")!.Open());
        var m = manifest.RootElement;
        Assert.Equal("roughcut-export/1", m.GetProperty("format").GetString());
        Assert.Equal(export.Id, m.GetProperty("exportId").GetGuid());
        Assert.Equal(job.Id, m.GetProperty("jobId").GetGuid());
        Assert.Equal(1, m.GetProperty("planRevision").GetInt32());
        Assert.Equal(64, m.GetProperty("approval").GetProperty("digest").GetString()!.Length);
        Assert.Equal(64, m.GetProperty("source").GetProperty("sha256").GetString()!.Length);
        Assert.Equal(6000, m.GetProperty("source").GetProperty("durationMs").GetInt64());
        Assert.Equal("unavailable", m.GetProperty("transcript").GetProperty("state").GetString());
        Assert.False(string.IsNullOrEmpty(m.GetProperty("tools").GetProperty("ffmpeg").GetString()));
        Assert.Equal(4000, m.GetProperty("outputDurationMs").GetInt64());
        Assert.Equal("[[0,1500,0,1500],[3500,6000,1500,4000]]", Ranges(m.GetProperty("ranges")));

        var summary = new StreamReader(zip.GetEntry("summary.txt")!.Open()).ReadToEnd();
        Assert.Contains("00:01.5", summary);
        Assert.Contains("00:03.5", summary);
        Assert.Contains("4000 ms", summary);
    }

    [Fact]
    public async Task The_package_includes_the_approved_transcript_revision_with_source_times()
    {
        app.WithDb(db =>
        {
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "ggml-base.en.bin", Language = "en",
                Timing = "approximate",
                Lines = [new TranscriptLine { Index = 0, StartMs = 0, EndMs = 1000, Available = true, RawText = "Beep won.", Text = "Beep one.", Edited = true }],
            });
            db.SaveChanges();
        });

        var (_, export) = await RenderAsync();
        using var zip = ZipFile.OpenRead(await FileAsync(export.Id, ExportFileKind.Package));

        using var transcript = JsonDocument.Parse(zip.GetEntry("transcript.json")!.Open());
        var line = transcript.RootElement.GetProperty("lines")[0];
        Assert.Equal(1, transcript.RootElement.GetProperty("revision").GetInt32());
        Assert.Equal("Beep one.", line.GetProperty("text").GetString());
        Assert.Equal("Beep won.", line.GetProperty("recognisedText").GetString());
        Assert.Equal(0, line.GetProperty("startMs").GetInt64());
        using var manifest = JsonDocument.Parse(zip.GetEntry("manifest.json")!.Open());
        Assert.Equal(1, manifest.RootElement.GetProperty("transcript").GetProperty("revision").GetInt32());
    }

    // Audit 2026-12 (issue 10): the manifest records the frozen detector settings and decisions of the approved
    // snapshot (FRD F-006), not an empty placeholder.
    [Fact]
    public async Task The_manifest_records_the_approved_settings_and_decisions()
    {
        var quiet = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.AnalysisRuns.Add(new AnalysisRun
            {
                ProjectId = project, Number = 1, ThresholdDbfs = -42.5, MinimumMs = 1200, HandleMs = 250,
                Candidates = [new Candidate { Id = quiet, ProjectId = project, Kind = CandidateKind.Quiet,
                    MeasuredStartMs = 1250, MeasuredEndMs = 3750, ProposedStartMs = 1500, ProposedEndMs = 3500 }],
            });
            db.SaveChanges();
        });
        var decided = (await Plans(p => p.DecideAsync(owner, project, 0, quiet, DecisionChoice.Remove, acknowledgeFlags: false))).Plan!;
        var approval = (await Plans(p => p.ApproveAsync(owner, project, decided.Revision, decided.Digest, reviewed: true))).ApprovalId!.Value;
        var submitted = await Exports(e => e.RequestAsync(owner, project, approval));
        var job = await UntilFinished(submitted.Job!.Id);
        Assert.True(job.State == JobState.Succeeded, $"{job.State}: {job.Error}\n{job.Log}");
        var export = Assert.Single(await Exports(e => e.ListAsync(owner, project)));

        using var zip = ZipFile.OpenRead(await FileAsync(export.Id, ExportFileKind.Package));
        using var manifest = JsonDocument.Parse(zip.GetEntry("manifest.json")!.Open());
        var settings = manifest.RootElement.GetProperty("settings");
        Assert.Equal(1, settings.GetProperty("analysis").GetInt32());
        Assert.Equal(-42.5, settings.GetProperty("thresholdDbfs").GetDouble());
        Assert.Equal(1200, settings.GetProperty("minimumMs").GetInt64());
        Assert.Equal(250, settings.GetProperty("handleMs").GetInt64());
        var decision = Assert.Single(manifest.RootElement.GetProperty("decisions").EnumerateArray());
        Assert.Equal(quiet.ToString(), decision.GetProperty("candidate").GetString());
        Assert.Equal("quiet", decision.GetProperty("kind").GetString());
        Assert.Equal("remove", decision.GetProperty("choice").GetString());
        var removed = Assert.Single(decision.GetProperty("removed").EnumerateArray());
        Assert.Equal((1500L, 3500L), (removed.GetProperty("sourceStartMs").GetInt64(), removed.GetProperty("sourceEndMs").GetInt64()));
        Assert.False(decision.GetProperty("flagsAcknowledged").GetBoolean());
    }

    [Fact]
    public async Task Nothing_is_left_in_the_private_work_or_staging_folders()
    {
        var (job, _) = await RenderAsync();

        Assert.Empty(Directory.Exists(Path.Combine(root, "jobs")) ? Directory.GetFileSystemEntries(Path.Combine(root, "jobs")) : []);
        // The published folder is named after its job, so deletion can find it even after a crash (F-008).
        Assert.Equal([job.Id.ToString("N")],
            Directory.GetDirectories(Path.Combine(root, "exports")).Select(Path.GetFileName).Where(n => n != ".staging"));
        var staging = Path.Combine(root, "exports", ".staging");
        Assert.Empty(Directory.Exists(staging) ? Directory.GetFileSystemEntries(staging) : []);
    }

    // ---- authority ----------------------------------------------------------------------------

    [Fact]
    public async Task A_render_request_for_an_approval_that_is_no_longer_current_is_refused()
    {
        var approval = await ApproveFixtureCutAsync();
        await Plans(p => p.RestoreAsync(owner, project, 1, 2000, 2500));

        var result = await Exports(e => e.RequestAsync(owner, project, approval));

        Assert.Equal(Changed, result.Error);
        app.WithDb(db => Assert.Empty(db.Jobs.Where(j => j.Type == JobType.Render)));
    }

    [Fact]
    public async Task An_approval_revoked_while_the_render_waits_or_runs_publishes_nothing()
    {
        var approval = await ApproveFixtureCutAsync();
        var job = (await Exports(e => e.RequestAsync(owner, project, approval))).Job!;
        await Plans(p => p.RestoreAsync(owner, project, 1, 2000, 2500));

        var finished = await UntilFinished(job.Id);

        Assert.Equal(JobState.Failed, finished.State);
        Assert.Equal(Changed, finished.Error);
        Assert.Empty(await Exports(e => e.ListAsync(owner, project)));
        var exports = Path.Combine(root, "exports");
        Assert.Empty(Directory.Exists(exports)
            ? Directory.GetFileSystemEntries(exports, "*", SearchOption.AllDirectories).Where(p => !p.EndsWith(".staging"))
            : []);
    }

    [Fact]
    public async Task Asking_again_for_the_same_approval_returns_the_same_job()
    {
        var approval = await ApproveFixtureCutAsync();

        var first = await Exports(e => e.RequestAsync(owner, project, approval));
        var second = await Exports(e => e.RequestAsync(owner, project, approval));
        await UntilFinished(first.Job!.Id);
        var afterwards = await Exports(e => e.RequestAsync(owner, project, approval));

        Assert.Equal(first.Job!.Id, second.Job!.Id);
        Assert.Equal(first.Job.Id, afterwards.Job!.Id);
        Assert.Single(await Exports(e => e.ListAsync(owner, project)));
    }

    [Fact]
    public async Task A_later_edit_marks_the_export_superseded_and_blocks_its_download()
    {
        var (_, export) = await RenderAsync();

        await Plans(p => p.RestoreAsync(owner, project, 1, 2000, 2500));

        var listed = Assert.Single(await Exports(e => e.ListAsync(owner, project)));
        Assert.False(listed.Current);
        Assert.Equal(1, listed.PlanRevision);
        Assert.Equal(Changed, (await Exports(e => e.FileAsync(owner, export.Id, ExportFileKind.Video))).Error);
        Assert.Equal(Changed, (await Exports(e => e.FileAsync(owner, export.Id, ExportFileKind.Package))).Error);
    }

    [Fact]
    public async Task Another_owner_cannot_request_list_or_download()
    {
        var (_, export) = await RenderAsync();
        app.WithDb(db =>
        {
            db.Users.Add(new IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            db.SaveChanges();
        });
        var approval = (await Plans(p => p.ApprovedSnapshotAsync(project)))!.Id;

        Assert.Equal(NotYours, (await Exports(e => e.RequestAsync("someone-else", project, approval))).Error);
        Assert.Empty(await Exports(e => e.ListAsync("someone-else", project)));
        Assert.Equal(NotYours, (await Exports(e => e.FileAsync("someone-else", export.Id, ExportFileKind.Video))).Error);
    }

    [Fact]
    public async Task The_owner_downloads_over_HTTP_privately_and_others_get_nothing()
    {
        var (_, export) = await RenderAsync();
        var client = await app.SignedInClientAsync(Email, Password);

        var video = await client.GetAsync($"/Exports/{export.Id}/video");
        var package = await client.GetAsync($"/Exports/{export.Id}/package");
        var unknown = await client.GetAsync($"/Exports/{Guid.NewGuid()}/video");
        var anonymous = await app.CreateClient(new() { AllowAutoRedirect = false }).GetAsync($"/Exports/{export.Id}/video");

        Assert.Equal(HttpStatusCode.OK, video.StatusCode);
        Assert.Equal("video/mp4", video.Content.Headers.ContentType!.MediaType);
        Assert.Equal("no-store", video.Headers.CacheControl!.ToString());
        Assert.Equal("rough-cut.mp4", video.Content.Headers.ContentDisposition!.FileName?.Trim('"'));
        Assert.Equal(HttpStatusCode.OK, package.StatusCode);
        Assert.Equal("application/zip", package.Content.Headers.ContentType!.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, anonymous.StatusCode);
    }

    [Fact]
    public async Task Without_FFmpeg_the_render_fails_with_the_setup_message()
    {
        app.Dispose();
        await StartAsync(WithTools(ffmpeg: false));
        var approval = await ApproveFixtureCutAsync();

        var job = (await Exports(e => e.RequestAsync(owner, project, approval))).Job!;
        var finished = await UntilFinished(job.Id);

        Assert.Equal(JobState.Failed, finished.State);
        Assert.Equal(Unavailable, finished.Error);
        Assert.Empty(await Exports(e => e.ListAsync(owner, project)));
    }

    [Fact]
    public async Task An_approval_revoked_during_the_render_is_refused_at_publication_and_its_files_removed()
    {
        // No background worker here: the test runs the handler itself, so it can edit mid-render.
        app.Dispose();
        await StartAsync(new TestApp(services =>
        {
            services.Configure<LocalToolsOptions>(tools =>
            {
                tools.FfprobePath = TestTools.Ffprobe();
                tools.FfmpegPath = TestTools.Ffmpeg();
            });
            var worker = services.Single(d => d.ImplementationType == typeof(JobWorker));
            services.Remove(worker);
        }));
        var approval = await ApproveFixtureCutAsync();
        var job = (await Exports(e => e.RequestAsync(owner, project, approval))).Job!;
        var handler = app.Services.GetServices<IJobHandler>().OfType<RenderHandler>().Single();
        var run = new JobRun(job.Id, project, 1, new CappedLog(), async (stage, _) =>
        {
            if (stage == "Packaging") await Plans(p => p.RestoreAsync(owner, project, 1, 2000, 2500));
        });

        var outcome = await handler.RunAsync(run, CancellationToken.None);

        Assert.True(outcome.Succeeded);   // the render itself was fine; the approval changed meanwhile
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoughCutDb>();
            var refused = await Assert.ThrowsAsync<PublishRefusedException>(() => outcome.Publish!(db));
            Assert.Equal(Changed, refused.Message);
        }
        await outcome.Discard!();
        var exports = Path.Combine(root, "exports");
        Assert.Empty(Directory.GetFileSystemEntries(exports, "*", SearchOption.AllDirectories)
            .Where(p => Path.GetFileName(p) != ".staging"));
    }

    // 2026-12 final review, finding 1: every tool a render starts is recorded on its job while it runs and released only
    // after its exit is seen, the output check's ffprobe included (not only FFmpeg): deletion and recovery wait for it.
    [Fact]
    public async Task Every_tool_the_render_starts_is_recorded_until_its_exit_is_seen()
    {
        app.Dispose();
        await StartAsync(new TestApp(services =>
        {
            services.Configure<LocalToolsOptions>(tools =>
            {
                tools.FfprobePath = TestTools.Ffprobe();
                tools.FfmpegPath = TestTools.Ffmpeg();
            });
            services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker)));
        }));
        var approval = await ApproveFixtureCutAsync();
        var job = (await Exports(e => e.RequestAsync(owner, project, approval))).Job!;
        var handler = app.Services.GetServices<IJobHandler>().OfType<RenderHandler>().Single();
        var started = new List<int>();
        var exited = new List<int>();
        var watch = new ToolWatch(
            (pid, _) => { lock (started) started.Add(pid); return Task.CompletedTask; },
            pid => { lock (exited) exited.Add(pid); return Task.CompletedTask; });
        var run = new JobRun(job.Id, project, 1, new CappedLog(), (_, _) => Task.CompletedTask) { Tools = watch };

        var outcome = await handler.RunAsync(run, CancellationToken.None);

        Assert.True(outcome.Succeeded, run.Log.ToString());
        // FFmpeg's version, the render, the ffprobe output check and the full decode: four tools, each released.
        Assert.Equal(4, started.Count);
        Assert.Equal(started, exited);
        await outcome.Discard!();
    }

    [Fact]
    public async Task A_damaged_saved_snapshot_with_out_of_order_ranges_starts_no_render()
    {
        var approval = await ApproveFixtureCutAsync();
        app.WithDb(db =>
        {
            var saved = db.Approvals.Single(a => a.Id == approval);
            saved.Snapshot = saved.Snapshot.Replace("\"kept\":[[0,1500],[3500,6000]]", "\"kept\":[[3500,6000],[0,1500]]");
            db.SaveChanges();
        });

        var job = (await Exports(e => e.RequestAsync(owner, project, approval))).Job!;
        var finished = await UntilFinished(job.Id);

        Assert.Equal(JobState.Failed, finished.State);
        Assert.Equal("Check the highlighted fields or time ranges.", finished.Error);
        Assert.Empty(await Exports(e => e.ListAsync(owner, project)));
    }

    [Fact]
    public async Task A_changed_original_is_not_rendered()
    {
        var approval = await ApproveFixtureCutAsync();
        string path = "";
        app.WithDb(db => path = db.Sources.Single(s => s.ProjectId == project).StoredPath!);
        await File.AppendAllTextAsync(path, "x");   // no longer the approved bytes

        var job = (await Exports(e => e.RequestAsync(owner, project, approval))).Job!;
        var finished = await UntilFinished(job.Id);

        Assert.Equal(JobState.Failed, finished.State);
        Assert.Equal(Changed, finished.Error);
        Assert.Empty(await Exports(e => e.ListAsync(owner, project)));
    }

    [Fact]
    public async Task A_render_that_cannot_be_checked_is_not_published()
    {
        // The checker cannot read the output (here: it is pointed at the wrong program), so nothing counts.
        app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<LocalToolsOptions>>().Value.FfprobePath = TestTools.Ffmpeg();
        var approval = await ApproveFixtureCutAsync();

        var job = (await Exports(e => e.RequestAsync(owner, project, approval))).Job!;
        var finished = await UntilFinished(job.Id);

        Assert.Equal(JobState.Failed, finished.State);
        Assert.Equal("Processing did not finish. No new completed export is available.", finished.Error);
        Assert.Empty(await Exports(e => e.ListAsync(owner, project)));
    }

    // ---- independent measurement helpers -------------------------------------------------------

    static string Ranges(JsonElement ranges) => "[" + string.Join(",", ranges.EnumerateArray().Select(r =>
        $"[{r.GetProperty("sourceStartMs")},{r.GetProperty("sourceEndMs")},{r.GetProperty("outputStartMs")},{r.GetProperty("outputEndMs")}]")) + "]";

    // Mean brightness of every frame (scaled to one grey pixel); a flash is a bright frame after a dark one.
    static async Task<List<long>> FlashOnsetsAsync(string video)
    {
        var luma = await DecodeAsync(video, "-vf", "scale=1:1:flags=area,format=gray", "-f", "rawvideo");
        var onsets = new List<long>();
        for (var i = 0; i < luma.Length; i++)
            if (luma[i] > 200 && (i == 0 || luma[i - 1] <= 200)) onsets.Add(i * 1000L / 30);
        return onsets;
    }

    // Mono 48 kHz samples; a beep starts where the level rises after at least 100 ms of silence.
    static async Task<List<long>> BeepOnsetsAsync(string video)
    {
        var pcm = await DecodeAsync(video, "-vn", "-ac", "1", "-ar", "48000", "-f", "s16le");
        var onsets = new List<long>();
        var quiet = 4800;
        for (var i = 0; i + 1 < pcm.Length; i += 2)
        {
            var sample = Math.Abs((int)BitConverter.ToInt16(pcm, i));
            if (sample > 3000)
            {
                if (quiet >= 4800) onsets.Add(i / 2 * 1000L / 48000);
                quiet = 0;
            }
            else quiet++;
        }
        return onsets;
    }

    static async Task<byte[]> DecodeAsync(string video, params string[] output)
    {
        var file = Path.GetTempFileName();
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(TestTools.Ffmpeg(),
                ["-v", "error", "-y", "-i", video, .. output, file]) { UseShellExecute = false, RedirectStandardError = true })!;
            var errors = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, errors);
            return await File.ReadAllBytesAsync(file);
        }
        finally { File.Delete(file); }
    }
}
