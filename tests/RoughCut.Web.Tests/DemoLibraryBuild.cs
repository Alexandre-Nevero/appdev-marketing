using System.Net;
using System.Net.Http.Headers;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Analysis;
using RoughCut.Web.Controllers;
using RoughCut.Web.Screens;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// Builds wwwroot/media/demos/{slug}/demo.json and peaks.json by putting the demo recording through the real app, the way
// an owner's upload goes: import, normalize, whisper.cpp, the automatic first pass (confirm the transcript's take
// proposals, find suggestions), then the editor's own screen builder. Whatever that run finds is what the public demo
// shows; nothing is edited afterwards. Needs FFmpeg, whisper.cpp and the base model (TestTools). Run by hand:
//   dotnet test --filter "FullyQualifiedName~DemoLibraryBuild"
[Explicit("Rewrites the committed demo data; run by hand after changing a demo recording.")]
[Category("DemoBuild")]
public sealed class DemoLibraryBuild
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";

    [TestCase("podcast")]
    [TestCase("lesson")]
    [TestCase("product")]
    public async Task Build(string slug)
    {
        var project = DemoLibrary.Find(slug) ?? throw new ArgumentException($"No demo project {slug}.");
        var folder = Path.Combine(WebRoot(), "media", "demos", slug);
        var video = Path.Combine(folder, $"{slug}.mp4");
        Assert.That(File.Exists(video), Is.True, video);

        using var app = new TestApp(services => services.Configure<LocalToolsOptions>(tools =>
        {
            tools.FfprobePath = TestTools.Ffprobe();
            tools.FfmpegPath = TestTools.Ffmpeg();
            tools.WhisperCliPath = TestTools.Whisper();
            tools.WhisperModelPath = TestTools.WhisperModel();
        }));
        await app.CreateOwnerAsync(Email, Password);
        using var client = await app.SignedInClientAsync(Email, Password);

        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Projects/New"));
        var token = page.QuerySelector("form[action='/Projects/Import'] input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        using var form = new MultipartFormDataContent
        {
            { new StringContent(project.Title), "Title" },
            { new StringContent("true"), "Consent" },
            { new StringContent(token), "__RequestVerificationToken" },
        };
        var recording = new ByteArrayContent(await File.ReadAllBytesAsync(video));
        recording.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        form.Add(recording, "Recording", $"{slug}.mp4");
        Assert.That((await client.PostAsync("/Projects/Import", form)).StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        Guid projectId = default;
        string ownerId = "";
        app.WithDb(db => (projectId, ownerId) = db.Projects.Select(p => new { p.Id, p.OwnerId }).AsEnumerable()
            .Select(p => (p.Id, p.OwnerId)).Single());
        await Settled(app, projectId);

        // The automatic first pass, one step at a time, exactly as the job worker runs it between jobs.
        for (var step = 0; step < 10; step++)
        {
            using (var scope = app.Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<AutoPipeline>().AdvanceAsync(ownerId, projectId);
            await Settled(app, projectId);
            var analysed = false;
            app.WithDb(db => analysed = db.AnalysisRuns.Any(r => r.ProjectId == projectId));
            if (analysed) break;
        }

        DemoRecording? result = null;
        using (var scope = app.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<ApplicationDbContext>();
            var failed = await db.Jobs.Where(j => j.ProjectId == projectId && j.State != JobState.Succeeded)
                .Select(j => $"{j.Type}: {j.State} {j.Error}").ToListAsync();
            Assert.That(failed, Is.Empty);

            // The same calls the editor makes (ReviewController.ScreenAsync).
            var plan = (await services.GetRequiredService<PlanService>().CurrentAsync(ownerId, projectId))!;
            var entity = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == projectId);
            var source = await db.Sources.AsNoTracking().SingleAsync(s => s.ProjectId == projectId);
            var transcript = (await services.GetRequiredService<TranscriptService>().CurrentAsync(ownerId, projectId))!;
            var sections = await services.GetRequiredService<SectionService>().ListAsync(ownerId, projectId);
            var screen = ReviewScreenBuilder.Build(entity, source, plan, transcript, sections, null);
            Assert.That(transcript.State, Is.EqualTo(TranscriptState.Ready));

            var revision = await db.TranscriptRevisions.AsNoTracking()
                .SingleAsync(r => r.ProjectId == projectId && r.Number == transcript.Revision);
            var run = await db.AnalysisRuns.AsNoTracking().Where(r => r.ProjectId == projectId)
                .OrderByDescending(r => r.Number).FirstAsync();

            result = new DemoRecording(
                screen.SourceMs, source.Width, source.Height,
                [.. screen.Segments.Select(s => new DemoLine(s.Range?.Start, s.Range?.End, s.Words, s.Uncertain))],
                [.. screen.Sections.Select(s => new DemoSection(s.Name, s.Range.Start, s.Range.End))],
                [.. screen.Suggestions.Select(s => new DemoSuggestion(s.Kind, s.Range.Start, s.Range.End, s.Reason, s.Flag,
                    [.. s.Takes.Select(t => new DemoTake(t.Number, t.Range.Start, t.Range.End, t.Words))]))],
                new DemoAnalysis(revision.Tool, revision.ToolVersion, revision.Model, revision.ModelSha256 ?? "",
                    run.ThresholdDbfs, run.MinimumMs, run.HandleMs, screen.AnalysisNotes, DateTime.UtcNow));
        }

        var peaks = await client.GetAsync($"/Projects/{projectId}/peaks");
        Assert.That(peaks.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await File.WriteAllTextAsync(Path.Combine(folder, "peaks.json"), await peaks.Content.ReadAsStringAsync());
        await File.WriteAllTextAsync(Path.Combine(folder, "demo.json"), DemoLibrary.Serialize(result!) + "\n");
        TestContext.Out.WriteLine($"{slug}: {result!.Suggestions.Count} suggestions, {result.SourceMs} ms");
    }

    // Waits until no job of the project is queued or running.
    static async Task Settled(TestApp app, Guid projectId)
    {
        for (var i = 0; i < 6000; i++)
        {
            var busy = true;
            app.WithDb(db => busy = db.Jobs.Any(j => j.ProjectId == projectId
                && (j.State == JobState.Queued || j.State == JobState.Running || j.State == JobState.CancelRequested)));
            if (!busy) return;
            await Task.Delay(100);
        }
        throw new TimeoutException("The demo's jobs did not finish within 10 minutes.");
    }

    // Found from this source file, so it works whatever folder the tests are built into.
    static string WebRoot([System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(here)!); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "src", "RoughCut.Web", "wwwroot");
            if (Directory.Exists(root)) return root;
        }
        throw new DirectoryNotFoundException("src/RoughCut.Web/wwwroot was not found above this test file.");
    }
}
