using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// FRD F-001 and §5.3: the original plays only for its signed-in owner, with seeking (range requests),
// never from a public URL, and without revealing whether someone else's project exists (ERR-004).
public sealed class SourcePlaybackTests : IAsyncLifetime
{
    const string Owner = "owner";
    const string Password = "Correct-horse-9";
    static readonly byte[] Original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media", "valid.mp4"));

    readonly TestApp app = new();
    Guid mine, theirs, rejected, lost;

    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync(Owner, Password);
        var storage = app.Services.GetRequiredService<PrivateStorage>();
        app.WithDb(db =>
        {
            db.Users.Add(new IdentityUser { Id = "someone-else", UserName = "other", NormalizedUserName = "OTHER" });
            db.SaveChanges();
            var ownerId = db.Users.Single(u => u.UserName == Owner).Id;
            mine = Seed(db, storage, ownerId, SourceState.Ready, keepFile: true);
            theirs = Seed(db, storage, "someone-else", SourceState.Ready, keepFile: true);
            rejected = Seed(db, storage, ownerId, SourceState.Rejected, keepFile: false);
            lost = Seed(db, storage, ownerId, SourceState.Ready, keepFile: false);   // database row, file gone
        });
    }

    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    static Guid Seed(RoughCutDb db, PrivateStorage storage, string owner, SourceState state, bool keepFile)
    {
        var project = new Project { OwnerId = owner, Title = "Lesson", State = state };
        var folder = Path.Combine(storage.Root, "sources", project.Id.ToString("N"));
        var path = Path.Combine(folder, "original.mp4");
        db.Projects.Add(project);
        db.Sources.Add(new Source
        {
            ProjectId = project.Id,
            DisplayName = "valid.mp4",
            Sha256 = "x",
            StoredPath = state == SourceState.Ready ? path : null,
        });
        db.SaveChanges();
        // Written only once its source row is saved: the app's start-up cleanup removes original folders no source owns.
        if (keepFile)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(path, Original);
        }
        return project.Id;
    }

    static async Task<HttpResponseMessage> Get(HttpClient client, Guid id, RangeHeaderValue? range = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/Projects/{id}/source");
        request.Headers.Range = range;
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task The_owner_gets_the_original_byte_for_byte()
    {
        var response = await Get(await app.SignedInClientAsync(Owner, Password), mine);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("video/mp4", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Original, await response.Content.ReadAsByteArrayAsync());
        Assert.Contains("bytes", response.Headers.AcceptRanges);   // tells the browser it can seek
    }

    [Fact]
    public async Task Seeking_returns_just_the_requested_bytes()
    {
        var client = await app.SignedInClientAsync(Owner, Password);

        var start = await Get(client, mine, new RangeHeaderValue(0, 99));
        var end = await Get(client, mine, new RangeHeaderValue(80_000, null));

        Assert.Equal(HttpStatusCode.PartialContent, start.StatusCode);
        Assert.Equal(Original[..100], await start.Content.ReadAsByteArrayAsync());
        Assert.Equal("bytes 0-99/80962", start.Content.Headers.ContentRange?.ToString());
        Assert.Equal(HttpStatusCode.PartialContent, end.StatusCode);
        Assert.Equal(Original[80_000..], await end.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Without_signing_in_there_is_no_video_only_the_sign_in_page()
    {
        var anonymous = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await Get(anonymous, mine);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/SignIn", response.Headers.Location?.PathAndQuery ?? response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Someone_elses_project_looks_exactly_like_one_that_does_not_exist()
    {
        var client = await app.SignedInClientAsync(Owner, Password);

        var other = await Get(client, theirs);
        var missing = await Get(client, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(await missing.Content.ReadAsStringAsync(), await other.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_rejected_project_has_no_playable_original()
    {
        var response = await Get(await app.SignedInClientAsync(Owner, Password), rejected);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_missing_file_is_not_found_rather_than_an_error()
    {
        var response = await Get(await app.SignedInClientAsync(Owner, Password), lost);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Private_video_is_never_cached_or_reinterpreted_by_the_browser()
    {
        var response = await Get(await app.SignedInClientAsync(Owner, Password), mine);

        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }
}
