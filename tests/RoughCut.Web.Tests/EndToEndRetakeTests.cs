using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// Step 6 (required): full end-to-end retake workflow on a real 23.98 fps NASA Artemis II restart clip
// (Normalize -> word-timed transcript -> Analyze -> Proposal -> Confirm pair -> Remove take 1 -> Approve -> Render -> Download).
[Category("RealMedia")]
public sealed class EndToEndRetakeTests
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    static TestApp WithTools() => new(services => services.Configure<LocalToolsOptions>(tools =>
    {
        tools.FfprobePath = TestTools.Ffprobe();
        tools.FfmpegPath = TestTools.Ffmpeg();
    }));

    TestApp app = null!;
    HttpClient client = null!;

    [SetUp]
    public async Task InitializeAsync()
    {
        app = WithTools();
        await app.CreateOwnerAsync(Email, Password);
        client = await app.SignedInClientAsync(Email, Password);
    }

    [TearDown]
    public Task DisposeAsync()
    {
        client.Dispose();
        app.Dispose();
        return Task.CompletedTask;
    }

    [Test]
    public async Task Normalize_propose_confirm_remove_approve_render_and_download_produces_expected_cut_duration()
    {
        // 1. Import the 23.98 fps NASA restart clip -> enters Preparing and queues Normalize.
        var list = await Page("/Projects");
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Artemis II restart"), "Title" },
            { new StringContent("true"), "Consent" },
            { new StringContent(Token(list, "/Projects/Import")!), "__RequestVerificationToken" },
        };
        var recording = new ByteArrayContent(await File.ReadAllBytesAsync(Path.Combine(Fixtures, "nasa-restart-6s.mp4")));
        recording.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        form.Add(recording, "Recording", "nasa-restart-6s.mp4");

        var imported = await client.PostAsync("/Projects/Import", form);
        Assert.That(imported.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        Guid projectId = default;
        app.WithDb(db => projectId = Expect.Single(db.Projects).Id);

        // 2. Wait for Normalize job to finish -> project becomes Ready with a 30 fps working copy.
        var normalizeJob = await UntilFinished(projectId, JobType.Normalize);
        Assert.That(normalizeJob.State, Is.EqualTo(JobState.Succeeded), $"{normalizeJob.State}: {normalizeJob.Error}\n{normalizeJob.Log}");

        long sourceDurationMs = 0;
        app.WithDb(db =>
        {
            var project = db.Projects.Single(p => p.Id == projectId);
            var source = db.Sources.Single(s => s.ProjectId == projectId);
            Assert.That(project.State, Is.EqualTo(SourceState.Ready));
            Assert.That(source.FramesPerSecond, Is.EqualTo(30));
            Assert.That(source.StoredPath, Is.Not.EqualTo(source.OriginalPath));
            sourceDurationMs = source.DurationMs;
        });

        // 3. Seed the word-timed transcript revision directly into RoughCutDb (test-only helper so the test runs
        //    even when whisper-cli is absent). Timings are from the NASA clip's real restart:
        //    "the first flight," (2100..2860 ms) followed by "the first crude flight of the Orion spacecraft," (2860..4610 ms).
        SeedWordTimedTranscript(projectId, sourceDurationMs);

        // 4. Run Analyze so the latest analysis run is current for transcript revision 1.
        var reviewBefore = await Page($"/Projects/{projectId}/Review");
        var analyzePost = await client.PostAsync($"/Projects/{projectId}/Source/Analyze",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(reviewBefore, "/Source/Analyze")!,
            }));
        Assert.That(analyzePost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var analyzeJob = await UntilFinished(projectId, JobType.Analyze);
        Assert.That(analyzeJob.State, Is.EqualTo(JobState.Succeeded), $"{analyzeJob.State}: {analyzeJob.Error}\n{analyzeJob.Log}");

        // 5. Load Review Source -> verify #possible-retakes proposes the restart and confirm it in one click.
        var reviewReady = await Page($"/Projects/{projectId}/Review");
        var confirmForm = reviewReady.QuerySelector("#possible-retakes form[action$='/Source/Proposals']");
        Assert.That(confirmForm, Is.Not.Null, "expected a confirmable retake proposal");
        var key = confirmForm!.QuerySelector("input[name=key]")!.GetAttribute("value")!;
        var transcriptRevision = confirmForm.QuerySelector("input[name=transcriptRevision]")!.GetAttribute("value")!;
        var confirmToken = confirmForm.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        var confirmed = await client.PostAsync($"/Projects/{projectId}/Source/Proposals",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = confirmToken,
                ["transcriptRevision"] = transcriptRevision,
                ["key"] = key,
            }));
        Assert.That(confirmed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(confirmed.Headers.Location?.OriginalString,
            Is.EqualTo($"/Projects/{projectId}/Review?at={RoughCut.Web.Analysis.RetakeProposer.Ranges(key)![0].StartMs}"));

        // 6. Decide Remove on take 1 (and Keep any other pending quiet candidates if present).
        var reviewAfterConfirm = await Page($"/Projects/{projectId}/Review");
        var repeatForms = reviewAfterConfirm.QuerySelectorAll("form[action$='/Plan/Decide']");
        Assert.That(repeatForms.Length, Is.GreaterThanOrEqualTo(1));

        long removedTake1Ms = 0;
        var decidedRepeat = false;
        for (var step = 0; step < 20; step++)
        {
            var currentReview = await Page($"/Projects/{projectId}/Review");
            var planPage = await Page($"/Projects/{projectId}/Plan");
            var rev = Revision(planPage);

            // Find the repeat candidate's "Remove" (Keep take 2 / remove take 1) or any remaining pending candidate.
            Guid? repeatId = null;
            Guid? otherPendingId = null;
            app.WithDb(db =>
            {
                var latestRev = db.PlanRevisions.Include(r => r.Decisions)
                    .Where(r => r.ProjectId == projectId).OrderByDescending(r => r.Number).FirstOrDefault();
                var decidedIds = latestRev?.Decisions.Select(d => d.CandidateId).ToHashSet() ?? [];
                var pending = db.Candidates.Where(c => c.ProjectId == projectId && !c.Superseded).ToList()
                    .Where(c => !decidedIds.Contains(c.Id)).ToList();
                var rep = pending.FirstOrDefault(c => c.Kind == CandidateKind.Repeat);
                if (rep is not null)
                {
                    repeatId = rep.Id;
                    removedTake1Ms = rep.EarlierEndMs!.Value - rep.EarlierStartMs!.Value;
                }
                else
                {
                    otherPendingId = pending.FirstOrDefault()?.Id;
                }
            });

            if (repeatId is { } rid)
            {
                var decidePost = await client.PostAsync($"/Projects/{projectId}/Plan/Decide",
                    new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = Token(currentReview, "/Plan/Decide")!,
                        ["expectedRevision"] = rev,
                        ["candidateId"] = rid.ToString(),
                        ["choice"] = "RemoveEarlierTake",
                        ["acknowledgeFlags"] = "true",
                        ["returnUrl"] = $"/Projects/{projectId}/Review",
                    }));
                Assert.That(decidePost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
                decidedRepeat = true;
            }
            else if (otherPendingId is { } oid)
            {
                var decidePost = await client.PostAsync($"/Projects/{projectId}/Plan/Decide",
                    new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["__RequestVerificationToken"] = Token(currentReview, "/Plan/Decide")!,
                        ["expectedRevision"] = rev,
                        ["candidateId"] = oid.ToString(),
                        ["choice"] = "Keep",
                        ["returnUrl"] = $"/Projects/{projectId}/Review",
                    }));
                Assert.That(decidePost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            }
            else
            {
                break;
            }
        }
        Assert.That(decidedRepeat, Is.True, "expected to decide Remove on the confirmed repeat candidate");
        Assert.That(removedTake1Ms, Is.GreaterThan(0));

        // 7. Approve the exact plan revision.
        var planToApprove = await Page($"/Projects/{projectId}/Plan");
        var approvePost = await client.PostAsync($"/Projects/{projectId}/Plan",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(planToApprove, $"/Projects/{projectId}/Plan")!,
                ["expectedRevision"] = Revision(planToApprove),
                ["digest"] = Digest(planToApprove),
                ["reviewed"] = "true",
            }));
        Assert.That(approvePost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        // 8. Render and wait for completion.
        var exportPage = await Page($"/Projects/{projectId}/Export");
        var renderForm = Expect.Single(exportPage.QuerySelectorAll($"form[action='/Projects/{projectId}/Export/Render']"));
        var renderPost = await client.PostAsync($"/Projects/{projectId}/Export/Render",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(exportPage, "/Export/Render")!,
                ["approvalId"] = renderForm.QuerySelector("input[name=approvalId]")!.GetAttribute("value")!,
            }));
        Assert.That(renderPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var renderJob = await UntilFinished(projectId, JobType.Render);
        Assert.That(renderJob.State, Is.EqualTo(JobState.Succeeded), $"{renderJob.State}: {renderJob.Error}\n{renderJob.Log}");

        // 9. Download video & package, probe the downloaded MP4, and verify duration matches expected cut (Q:render: <= 1 frame at 30 fps).
        var doneExportPage = await Page($"/Projects/{projectId}/Export");
        var videoHref = doneExportPage.QuerySelectorAll("a[href^='/Exports/']")
            .First(a => a.GetAttribute("href")!.EndsWith("/video")).GetAttribute("href")!;
        var exportId = Guid.Parse(videoHref.Split('/')[2]);

        var videoBytes = await client.GetByteArrayAsync($"/Exports/{exportId}/video");
        Assert.That(videoBytes, Is.Not.Empty);

        var tempVideo = Path.Combine(Path.GetTempPath(), $"roughcut-e2e-{Guid.NewGuid():N}.mp4");
        try
        {
            await File.WriteAllBytesAsync(tempVideo, videoBytes);
            var probe = new MediaProbe(Options.Create(new LocalToolsOptions { FfprobePath = TestTools.Ffprobe() }));
            var renderedReport = await probe.ProbeAsync(tempVideo);
            Assert.That(renderedReport, Is.Not.Null);
            Assert.That(MediaFormat.Check(renderedReport!).Supported, Is.True);

            var expectedOutputMs = sourceDurationMs - removedTake1Ms;
            Assert.That(renderedReport!.DurationMs, Is.EqualTo(expectedOutputMs).Within(34),
                $"expected {expectedOutputMs} ms (source {sourceDurationMs} ms - removed take 1 {removedTake1Ms} ms), got {renderedReport.DurationMs} ms");
        }
        finally
        {
            if (File.Exists(tempVideo)) File.Delete(tempVideo);
        }

        // Package manifest also records the normalized working copy and original SHA-256.
        var packageBytes = await client.GetByteArrayAsync($"/Exports/{exportId}/package");
        using var zip = new ZipArchive(new MemoryStream(packageBytes));
        using var reader = new StreamReader(zip.GetEntry("manifest.json")!.Open());
        using var manifest = JsonDocument.Parse(await reader.ReadToEndAsync());
        Assert.That(manifest.RootElement.GetProperty("source").GetProperty("workingCopy").GetBoolean(), Is.True);
    }

    void SeedWordTimedTranscript(Guid projectId, long durationMs)
    {
        // Real NASA Artemis II restart phrase inside nasa-restart-6s.mp4 (shifted from 38.0 s of sample.mp4).
        var words = new List<TranscriptWord>
        {
            new("Artemis", 1_000, 1_450, 950, 1_480),
            new("II", 1_480, 1_700, 1_480, 1_750),
            new("is", 1_750, 2_050, 1_750, 2_080),
            new("the", 2_100, 2_280, 2_080, 2_290),
            new("first", 2_300, 2_550, 2_290, 2_570),
            new("flight,", 2_580, 2_840, 2_570, 2_860),
            new("the", 2_880, 3_040, 2_860, 3_050),
            new("first", 3_060, 3_320, 3_050, 3_340),
            new("crude", 3_350, 3_620, 3_340, 3_640),
            new("flight", 3_650, 3_920, 3_640, 3_940),
            new("of", 3_950, 4_080, 3_940, 4_090),
            new("the", 4_100, 4_220, 4_090, 4_230),
            new("Orion", 4_240, 4_440, 4_230, 4_450),
            new("spacecraft,", 4_460, Math.Min(4_800, durationMs - 200), 4_450, Math.Min(4_850, durationMs - 100)),
        };
        var text = string.Join(' ', words.Select(w => w.Text));
        app.WithDb(db =>
        {
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = projectId,
                Number = 1,
                Tool = "whisper.cpp",
                Model = "ggml-base.bin",
                Language = "en",
                Timing = "approximate",
                Lines =
                [
                    new TranscriptLine
                    {
                        Index = 0,
                        StartMs = words[0].StartMs,
                        EndMs = words[^1].EndMs,
                        Available = true,
                        RawText = text,
                        Text = text,
                        Words = WordTimes.Serialize(words),
                    },
                ],
            });
            db.SaveChanges();
        });
    }

    static string Revision(IDocument page) =>
        page.QuerySelector("form[data-approve-form] input[name=expectedRevision]")!.GetAttribute("value")!;

    static string Digest(IDocument page) =>
        page.QuerySelector("form[data-approve-form] input[name=digest]")!.GetAttribute("value")!;

    static string? Token(IDocument page, string actionFragment)
    {
        var form = page.QuerySelectorAll("form")
            .FirstOrDefault(f => f.GetAttribute("action")?.Contains(actionFragment, StringComparison.Ordinal) == true);
        return form?.QuerySelector("input[name=__RequestVerificationToken]")?.GetAttribute("value");
    }

    async Task<IDocument> Page(string path) => new HtmlParser().ParseDocument(await client.GetStringAsync(path));

    async Task<JobRecord> UntilFinished(Guid projectId, JobType type)
    {
        for (var i = 0; i < 900; i++)
        {
            JobRecord? job = null;
            app.WithDb(db => job = db.Jobs.AsNoTracking()
                .Where(j => j.ProjectId == projectId && j.Type == type)
                .OrderByDescending(j => j.CreatedAtUtc)
                .FirstOrDefault());
            if (job is not null && job.State is not (JobState.Queued or JobState.Running or JobState.CancelRequested))
                return job;
            await Task.Delay(100);
        }
        throw new TimeoutException($"The {type} job did not finish within 90 seconds.");
    }
}
