using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Identity;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

public sealed class RetryNormalizeTests
{
    // Leave queued jobs in place so the assertions never race a real normalize run.
    readonly TestApp app = new(services =>
        services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
    readonly Guid project = Guid.NewGuid();
    readonly string hash = new('a', 64);
    string owner = "";
    HttpClient client = null!;

    [SetUp]
    public async Task SetUp()
    {
        await app.CreateOwnerAsync("owner", "Correct-horse-9");
        client = await app.SignedInClientAsync("owner", "Correct-horse-9");
        app.WithDb(db => owner = db.Users.Single().Id);
    }

    [TearDown]
    public void TearDown() => app.Dispose();

    void Seed(SourceState state, bool foreign = false)
    {
        var original = Path.Combine(app.Root, "lesson.mp4");
        File.WriteAllBytes(original, [1, 2, 3]);
        app.WithDb(db =>
        {
            var ownerId = foreign ? db.Users.Add(new IdentityUser("other")).Entity.Id : owner;
            db.Projects.Add(new Project { Id = project, OwnerId = ownerId, Title = "Lesson", State = state });
            db.Sources.Add(new Source
            {
                ProjectId = project, DisplayName = "lesson.mp4", Sha256 = hash, DurationMs = 6000,
                OriginalPath = original, OriginalSha256 = hash,
            });
            db.SaveChanges();
        });
    }

    async Task<HttpResponseMessage> Retry()
    {
        var page = await new HtmlParser().ParseDocumentAsync(await client.GetStringAsync("/Projects"));
        var token = page.QuerySelector("form input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        return await client.PostAsync($"/Projects/{project}/RetryNormalize",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
    }

    [Test]
    public async Task The_owner_can_retry_a_failed_normalization_while_preparing()
    {
        // Arrange
        Seed(SourceState.Preparing);
        var failed = new JobRecord
        {
            ProjectId = project, OwnerId = owner, Type = JobType.Normalize,
            RequestKey = NormalizeHandler.RequestKey(hash), State = JobState.Failed,
        };
        app.WithDb(db =>
        {
            db.Jobs.Add(failed);
            db.SaveChanges();
        });

        // Act
        using var response = await Retry();

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        // Back to the project's own page, which shows the preparation running again.
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo($"/Projects/{project}"));
        app.WithDb(db =>
        {
            Assert.That(db.Jobs.Single(j => j.Id == failed.Id).State, Is.EqualTo(JobState.Failed));
            var retry = db.Jobs.Single(j => j.Id != failed.Id);
            Assert.That((retry.ProjectId, retry.OwnerId, retry.Type, retry.State, retry.RequestKey),
                Is.EqualTo((project, owner, JobType.Normalize, JobState.Queued, failed.RequestKey)));
        });
    }

    [Test]
    public async Task Another_owners_preparing_project_returns_not_found_and_queues_nothing()
    {
        // Arrange
        Seed(SourceState.Preparing, foreign: true);

        // Act
        using var response = await Retry();

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        app.WithDb(db => Assert.That(db.Jobs.Any(), Is.False));
    }

    [Test]
    public async Task A_ready_project_cannot_be_queued_for_normalization_again()
    {
        // Arrange
        Seed(SourceState.Ready);

        // Act
        using var response = await Retry();

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        app.WithDb(db => Assert.That(db.Jobs.Any(), Is.False));
    }
}
