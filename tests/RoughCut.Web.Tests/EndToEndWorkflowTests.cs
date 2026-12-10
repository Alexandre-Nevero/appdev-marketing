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
[Trait("Category", "RealMedia")]
public sealed class EndToEndWorkflowTests : IAsyncLifetime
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

    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync(Email, Password);
        client = await app.SignedInClientAsync(Email, Password);
    }

    public Task DisposeAsync()
    {
        client.Dispose();
        app.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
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
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            var location = response.Headers.Location!;
            Assert.StartsWith("/Account/SignIn", location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString);
        }
    }

    async Task Step2_SetupShowsTheRealTools()
    {
        var response = await client.GetAsync("/Setup");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await Read(response);

        Assert.Contains("FFmpeg", page.Body!.TextContent);
        Assert.Contains(Email, page.Body.TextContent);
        var ffmpeg = page.QuerySelectorAll(".tool-row").FirstOrDefault(row => row.TextContent.Contains("FFmpeg"));
        Assert.NotNull(ffmpeg);
        Assert.Equal("ready", ffmpeg.QuerySelector(".state")!.GetAttribute("data-state"));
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

        Assert.Equal(HttpStatusCode.Redirect, imported.StatusCode);
        Assert.Equal("/Projects", imported.Headers.Location?.OriginalString);

        var page = await Page("/Projects");
        var href = page.QuerySelectorAll("a[href]").Select(a => a.GetAttribute("href")!)
            .FirstOrDefault(h => Regex.IsMatch(h, "^/Projects/[0-9a-f-]{36}/Review$"));
        Assert.NotNull(href);
        project = Guid.Parse(href.Split('/')[2]);
        Assert.Contains("Pause lesson", page.Body!.TextContent);
        Assert.Contains("Ready", page.Body.TextContent);
        Assert.DoesNotContain(page.QuerySelectorAll("a[href]"), a => a.GetAttribute("href")!.StartsWith("/preview"));
    }

    async Task Step4_ReviewPlaysTheOriginal()
    {
        var review = await client.GetStringAsync($"/Projects/{project}/Review");
        Assert.Contains($"<video class=\"d5r-video\" src=\"/Projects/{project}/source\"", review);

        var media = await client.GetAsync($"/Projects/{project}/source");

        Assert.Equal(HttpStatusCode.OK, media.StatusCode);
        Assert.Equal("video/mp4", media.Content.Headers.ContentType?.MediaType);
        Assert.NotEmpty(await media.Content.ReadAsByteArrayAsync());
    }

    async Task Step5_AnalyzeFindsTheQuietSection()
    {
        var review = await Page($"/Projects/{project}/Review");
        var submitted = await client.PostAsync($"/Projects/{project}/Source/Analyze",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(review, "/Source/Analyze")!,
            }));

        Assert.Equal(HttpStatusCode.Redirect, submitted.StatusCode);
        var job = await UntilFinished(JobType.Analyze);
        Assert.True(job.State == JobState.Succeeded, $"{job.State}: {job.Error}\n{job.Log}");

        var page = await Page($"/Projects/{project}/Review");
        Assert.Contains("This part is quiet.", page.Body!.TextContent);
        Assert.Contains(page.QuerySelectorAll("#suggestions > li"), row => row.TextContent.Contains("Quiet section"));
    }

    async Task Step6_ApprovalIsRefusedWhileASuggestionIsPending()
    {
        var plan = await Page($"/Projects/{project}/Plan");
        var response = await Approve(plan, Revision(plan), Digest(plan));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(ReviewFirst, await response.Content.ReadAsStringAsync());
    }

    async Task Step7_DecidingInvalidatesTheOldApproval()
    {
        var before = await Page($"/Projects/{project}/Plan");
        var revision = Revision(before);
        var oldDigest = Digest(before);

        var review = await Page($"/Projects/{project}/Review");
        var decide = Assert.Single(review.QuerySelectorAll("form[action$='/Plan/Decide']"));

        var decided = await client.PostAsync($"/Projects/{project}/Plan/Decide",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(review, "/Plan/Decide")!,
                ["expectedRevision"] = revision,
                ["candidateId"] = decide.QuerySelector("input[name=candidateId]")!.GetAttribute("value")!,
                ["choice"] = "Remove",
                ["returnUrl"] = $"/Projects/{project}/Review",
            }));

        Assert.Equal(HttpStatusCode.Redirect, decided.StatusCode);

        var plan = await Page($"/Projects/{project}/Plan");
        var stale = await Approve(plan, revision, oldDigest);

        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        Assert.Contains(Changed, await stale.Content.ReadAsStringAsync());
    }

    async Task Step8_ApprovalWithCurrentRevisionSucceeds()
    {
        var plan = await Page($"/Projects/{project}/Plan");

        var approved = await Approve(plan, Revision(plan), Digest(plan));

        Assert.Equal(HttpStatusCode.Redirect, approved.StatusCode);
        Assert.Equal($"/Projects/{project}/Plan", approved.Headers.Location?.OriginalString);

        var page = await Page($"/Projects/{project}/Plan");
        Assert.Equal("Approved", page.QuerySelector(".plan-tag")!.TextContent.Trim());
        Assert.NotNull(page.QuerySelector($"a[href='/Projects/{project}/Export']"));
    }

    async Task<Guid> Step9_RenderProducesDownloads()
    {
        var export = await Page($"/Projects/{project}/Export");
        var render = Assert.Single(export.QuerySelectorAll($"form[action='/Projects/{project}/Export/Render']"));

        var submitted = await client.PostAsync($"/Projects/{project}/Export/Render",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = Token(export, "/Export/Render")!,
                ["approvalId"] = render.QuerySelector("input[name=approvalId]")!.GetAttribute("value")!,
            }));

        Assert.Equal(HttpStatusCode.Redirect, submitted.StatusCode);
        var job = await UntilFinished(JobType.Render);
        Assert.True(job.State == JobState.Succeeded, $"{job.State}: {job.Error}\n{job.Log}");

        var page = await Page($"/Projects/{project}/Export");
        var videoHref = page.QuerySelectorAll("a[href^='/Exports/']")
            .FirstOrDefault(a => a.GetAttribute("href")!.EndsWith("/video"));
        Assert.NotNull(videoHref);
        var exportId = Guid.Parse(videoHref.GetAttribute("href")!.Split('/')[2]);
        Assert.NotNull(page.QuerySelector($"a[href='/Exports/{exportId}/package']"));
        Assert.NotNull(page.QuerySelector($"video[src='/Exports/{exportId}/video']"));
        Assert.Contains(page.QuerySelectorAll("#package > li"), li => li.TextContent.Contains("manifest.json"));

        var video = await client.GetAsync($"/Exports/{exportId}/video");
        var package = await client.GetAsync($"/Exports/{exportId}/package");

        Assert.Equal(HttpStatusCode.OK, video.StatusCode);
        Assert.Equal("video/mp4", video.Content.Headers.ContentType?.MediaType);
        Assert.NotEmpty(await video.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.OK, package.StatusCode);
        Assert.Equal("application/zip", package.Content.Headers.ContentType?.MediaType);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(await package.Content.ReadAsByteArrayAsync()));
        Assert.Contains(zip.Entries, entry => entry.FullName == "manifest.json");
        return exportId;
    }

    async Task Step10_AnotherOwnerSeesNothing(Guid exportId)
    {
        using (var scope = app.Services.CreateScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>()
                .CreateAsync(new IdentityUser { UserName = SecondEmail, Email = SecondEmail }, Password);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        var other = await app.SignedInClientAsync(SecondEmail, Password);

        foreach (var path in new[]
                 {
                     $"/Projects/{project}/Review", $"/Projects/{project}/Plan", $"/Projects/{project}/Export",
                     $"/Projects/{project}/source", $"/Exports/{exportId}/video",
                 })
        {
            var response = await other.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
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

        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Projects/{project}/Review")).StatusCode);
    }

    async Task<HttpResponseMessage> Approve(IDocument plan, string revision, string digest) =>
        await client.PostAsync($"/Projects/{project}/Plan", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Token(plan, $"/Projects/{project}/Plan")!,
            ["expectedRevision"] = revision,
            ["digest"] = digest,
            ["reviewed"] = "true",
        }));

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
