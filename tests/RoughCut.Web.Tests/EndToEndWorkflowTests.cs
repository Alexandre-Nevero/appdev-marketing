using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// The whole owner workflow over real HTTP with the real FFmpeg on quiet-gap.mp4:
// import, review playback, real quiet-section analysis, decisions, approval, render, downloads,
// another owner seeing nothing, and deletion (F-001 to F-008).
[Category("RealMedia")]
public sealed class EndToEndWorkflowTests
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    const string SecondEmail = "second@example.com";
    const string Changed = "This project changed. Review the current version.";
    const string ReviewFirst = "Keep or review remaining suggestions before approving.";
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    static TestApp WithTools() => new(services => services.Configure<LocalToolsOptions>(tools =>
    {
        tools.FfprobePath = TestTools.Ffprobe();
        tools.FfmpegPath = TestTools.Ffmpeg();
    }));

    readonly TestApp app = WithTools();
    HttpClient client = null!;
    Guid project;

    [SetUp]
    public async Task InitializeAsync()
    {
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
    public async Task The_owner_takes_one_recording_from_import_to_download_and_deletes_it()
    {
        await Step1_AnonymousRequestsGoToSignIn();
        await Step2_SetupShowsTheRealTools();
        await Step3_ImportPutsAReadyProjectOnTheProjectsPage();
        await Step4_ReviewPlaysTheOriginal();
        await Step5_AnalyzeFindsTheQuietSection();
        await Step6_ApprovalIsRefusedWhileASuggestionIsPending();
        await Step7_DecidingInvalidatesTheOldApproval();
        await Step8_ApprovalWithCurrentRevisionSucceeds();
        var exportId = await Step9_RenderProducesDownloads();
        await Step10_AnotherOwnerSeesNothing(exportId);
        await Step11_DeleteRemovesTheProject();
    }

    async Task Step1_AnonymousRequestsGoToSignIn()
    {
        var anonymous = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        foreach (var path in new[]
                 {
                     "/Projects", "/Setup", $"/Projects/{Guid.NewGuid()}/Review", $"/Projects/{Guid.NewGuid()}/Plan",
                     $"/Projects/{Guid.NewGuid()}/Export",
                 })
        {
            var response = await anonymous.GetAsync(path);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            var location = response.Headers.Location!;
            Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Does.StartWith("/Account/SignIn"));
        }
    }

    async Task Step2_SetupShowsTheRealTools()
    {
        var response = await client.GetAsync("/Setup");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Read(response);

        Assert.That(page.Body!.TextContent, Does.Contain("FFmpeg"));
        Assert.That(page.Body.TextContent, Does.Contain(Email));
        var ffmpeg = page.QuerySelectorAll(".tool-row").FirstOrDefault(row => row.TextContent.Contains("FFmpeg"));
        Assert.That(ffmpeg, Is.Not.Null);
        Assert.That(ffmpeg.QuerySelector(".state")!.GetAttribute("data-state"), Is.EqualTo("ready"));
    }

    async Task Step3_ImportPutsAReadyProjectOnTheProjectsPage()
    {
        var list = await Page("/Projects");
        var token = Token(list, "/Projects/Import");
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Pause lesson"), "Title" },
            { new StringContent("true"), "Consent" },
            { new StringContent(token!), "__RequestVerificationToken" },
        };
        var recording = new ByteArrayContent(await File.ReadAllBytesAsync(Path.Combine(Fixtures, "quiet-gap.mp4")));
        recording.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        form.Add(recording, "Recording", "quiet-gap.mp4");

        var imported = await client.PostAsync("/Projects/Import", form);

        Assert.That(imported.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(imported.Headers.Location?.OriginalString, Does.Match("^/Projects/[0-9a-f-]{36}$"));

        var page = await Page("/Projects");
        var href = page.QuerySelectorAll("a[href]").Select(a => a.GetAttribute("href")!)
            .FirstOrDefault(h => Regex.IsMatch(h, "^/Projects/[0-9a-f-]{36}/Review$"));
        Assert.That(href, Is.Not.Null);
        project = Guid.Parse(href.Split('/')[2]);
        Assert.That(page.Body!.TextContent, Does.Contain("Pause lesson"));
        Assert.That(page.Body.TextContent, Does.Contain("Ready"));
        Expect.None(page.QuerySelectorAll("a[href]"), a => a.GetAttribute("href")!.StartsWith("/preview"));
    }

    async Task Step4_ReviewPlaysTheOriginal()
    {
        var review = await client.GetStringAsync($"/Projects/{project}/Review");
        Assert.That(review, Does.Contain($"<video data-video src=\"/Projects/{project}/source\""));

        var media = await client.GetAsync($"/Projects/{project}/source");

        Assert.That(media.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(media.Content.Headers.ContentType?.MediaType, Is.EqualTo("video/mp4"));
        Assert.That(await media.Content.ReadAsByteArrayAsync(), Is.Not.Empty);
    }

    async Task Step5_AnalyzeFindsTheQuietSection()
    {
        var review = await Page($"/Projects/{project}/Review");
        var submitted = await client.PostAsync($"/Projects/{project}/Source/Analyze",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(review, "/Source/Analyze")!,
            }));

        Assert.That(submitted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var job = await UntilFinished(JobType.Analyze);
        Assert.That(job.State == JobState.Succeeded, Is.True, $"{job.State}: {job.Error}\n{job.Log}");

        var page = await Page($"/Projects/{project}/Review");
        Assert.That(page.Body!.TextContent, Does.Contain("This part is quiet."));
        Expect.Some(page.QuerySelectorAll("#suggestions > li"), row => row.TextContent.Contains("Long pause"));
    }

    // Approval now happens on the final-cut page: Export approves the exact revision and digest it showed.
    async Task Step6_ApprovalIsRefusedWhileASuggestionIsPending()
    {
        var export = await Page($"/Projects/{project}/Export");
        Assert.That(export.QuerySelector("form[action$='/Export/Start']"), Is.Null);   // open suggestions come first
        Assert.That(export.Body!.TextContent, Does.Contain("Suggestions still open"));

        var review = await Page($"/Projects/{project}/Review");
        var refused = await Approve(export, Revision(review), Digest(review));

        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Page($"/Projects/{project}/Export")).Body!.TextContent, Does.Contain(ReviewFirst));
    }

    async Task Step7_DecidingInvalidatesTheOldApproval()
    {
        var review = await Page($"/Projects/{project}/Review");
        var revision = Revision(review);
        var oldDigest = Digest(review);
        var decide = Expect.Single(review.QuerySelectorAll("form[action$='/Plan/Decide']"));

        var decided = await client.PostAsync($"/Projects/{project}/Plan/Decide",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(review, "/Plan/Decide")!,
                ["expectedRevision"] = revision,
                ["candidateId"] = decide.QuerySelector("input[name=candidateId]")!.GetAttribute("value")!,
                ["choice"] = "Remove",
                ["returnUrl"] = $"/Projects/{project}/Review",
            }));

        Assert.That(decided.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var export = await Page($"/Projects/{project}/Export");
        var stale = await Approve(export, revision, oldDigest);

        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await Page($"/Projects/{project}/Export")).Body!.TextContent, Does.Contain(Changed));
        app.WithDb(db => Assert.That(db.Approvals.Count(a => a.ProjectId == project), Is.Zero));
    }

    async Task Step8_ApprovalWithCurrentRevisionSucceeds()
    {
        var export = await Page($"/Projects/{project}/Export");
        var start = Expect.Single(export.QuerySelectorAll($"form[action='/Projects/{project}/Export/Start']"));

        var approved = await Approve(export, start.QuerySelector("input[name=expectedRevision]")!.GetAttribute("value")!,
            start.QuerySelector("input[name=digest]")!.GetAttribute("value")!);

        Assert.That(approved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(approved.Headers.Location?.OriginalString, Is.EqualTo($"/Projects/{project}/Export"));
        app.WithDb(db => Assert.That(db.Approvals.Count(a => a.ProjectId == project && a.RevokedAtUtc == null), Is.EqualTo(1)));
        app.WithDb(db => Assert.That(db.Jobs.Count(j => j.ProjectId == project && j.Type == JobType.Render), Is.EqualTo(1)));
    }

    async Task<Guid> Step9_RenderProducesDownloads()
    {
        // Step 8's Export already asked for the render.
        var job = await UntilFinished(JobType.Render);
        Assert.That(job.State == JobState.Succeeded, Is.True, $"{job.State}: {job.Error}\n{job.Log}");

        var page = await Page($"/Projects/{project}/Export");
        var videoHref = page.QuerySelectorAll("a[href^='/Exports/']")
            .FirstOrDefault(a => a.GetAttribute("href")!.EndsWith("/video"));
        Assert.That(videoHref, Is.Not.Null);
        var exportId = Guid.Parse(videoHref.GetAttribute("href")!.Split('/')[2]);
        Assert.That(page.QuerySelector($"a[href='/Exports/{exportId}/package']"), Is.Not.Null);
        Assert.That(page.QuerySelector($"video[src='/Exports/{exportId}/video']"), Is.Not.Null);
        Expect.Some(page.QuerySelectorAll("#package > li"), li => li.TextContent.Contains("manifest.json"));

        var video = await client.GetAsync($"/Exports/{exportId}/video");
        var package = await client.GetAsync($"/Exports/{exportId}/package");

        Assert.That(video.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(video.Content.Headers.ContentType?.MediaType, Is.EqualTo("video/mp4"));
        Assert.That(await video.Content.ReadAsByteArrayAsync(), Is.Not.Empty);
        Assert.That(package.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(package.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/zip"));
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(await package.Content.ReadAsByteArrayAsync()));
        Expect.Some(zip.Entries, entry => entry.FullName == "manifest.json");
        return exportId;
    }

    async Task Step10_AnotherOwnerSeesNothing(Guid exportId)
    {
        using (var scope = app.Services.CreateScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>()
                .CreateAsync(new IdentityUser { UserName = SecondEmail, Email = SecondEmail }, Password);
            Assert.That(created.Succeeded, Is.True, string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        var other = await app.SignedInClientAsync(SecondEmail, Password);

        foreach (var path in new[]
                 {
                     $"/Projects/{project}/Review", $"/Projects/{project}/Plan", $"/Projects/{project}/Export",
                     $"/Projects/{project}/source", $"/Exports/{exportId}/video",
                 })
        {
            var response = await other.GetAsync(path);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }

        other.Dispose();
    }

    async Task Step11_DeleteRemovesTheProject()
    {
        var page = await Page("/Projects");
        var deleted = await client.PostAsync($"/Projects/{project}/Delete",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(page, "/Delete")!,
                ["confirm"] = "true",
            }));

        Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That((await client.GetAsync($"/Projects/{project}/Review")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    async Task<HttpResponseMessage> Approve(IDocument page, string revision, string digest) =>
        await client.PostAsync($"/Projects/{project}/Export/Start", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = page.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!,
            ["expectedRevision"] = revision,
            ["digest"] = digest,
            ["height"] = "",
        }));

    // The editor carries the plan revision and snapshot digest it shows.
    static string Revision(IDocument review) => review.QuerySelector("[data-editor]")!.GetAttribute("data-revision")!;

    static string Digest(IDocument review) => review.QuerySelector("[data-editor]")!.GetAttribute("data-digest")!;

    static string? Token(IDocument page, string actionFragment)
    {
        var form = page.QuerySelectorAll("form")
            .FirstOrDefault(f => f.GetAttribute("action")?.Contains(actionFragment, StringComparison.Ordinal) == true);
        return form?.QuerySelector("input[name=__RequestVerificationToken]")?.GetAttribute("value");
    }

    async Task<IDocument> Page(string path) => new HtmlParser().ParseDocument(await client.GetStringAsync(path));

    static async Task<IDocument> Read(HttpResponseMessage response) =>
        new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

    async Task<JobRecord> UntilFinished(JobType type)
    {
        for (var i = 0; i < 900; i++)
        {
            JobRecord? job = null;
            app.WithDb(db => job = db.Jobs.AsNoTracking()
                .Where(j => j.ProjectId == project && j.Type == type)
                .OrderByDescending(j => j.CreatedAtUtc)
                .FirstOrDefault());
            if (job is not null && job.State is not (JobState.Queued or JobState.Running or JobState.CancelRequested))
                return job;
            await Task.Delay(100);
        }
        throw new TimeoutException($"The {type} job did not finish within 90 seconds.");
    }
}
