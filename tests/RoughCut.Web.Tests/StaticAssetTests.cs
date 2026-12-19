using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace RoughCut.Web.Tests;

// Regression: a browser sends "Accept-Encoding: gzip, deflate, br", so MapStaticAssets picks the
// compressed .gz endpoint from the static web assets manifest. Outside Development the manifest was
// not loaded, the .gz file could not be found, and the response was 200 OK with zero bytes and no
// content type. Every environment must serve the full bytes.
public sealed class StaticAssetTests
{
    [TestCase("Development")]
    [TestCase("Production")]
    public async Task Gzipped_static_assets_serve_full_bytes_in_every_environment(string environment)
    {
        using var app = new TestApp(environment: environment);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Encoding", "gzip, deflate, br");

        await AssertAsset(client, "/css/cl.css", "text/css");
        await AssertAsset(client, "/icons/icons.svg", "image/svg+xml");
    }

    // Regression: sample media served through MapStaticAssets replays the full file, so a Range
    // request gets 200/full Content-Length instead of the requested slice and video playback/seeking
    // breaks. Sample media must be served from disk with RFC 9110 Range support in every environment.
    [TestCase("Development")]
    [TestCase("Production")]
    public async Task Sample_video_serves_exact_bytes_and_range_slices_in_every_environment(string environment)
    {
        using var app = new TestApp(environment: environment);
        using var client = SignedOutClient(app);
        var webRoot = app.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath;
        var expected = await File.ReadAllBytesAsync(Path.Combine(webRoot, "media", "sample", "take-1.mp4"));
        Assert.That(expected, Is.Not.Empty);

        using (var response = await client.GetAsync("/media/sample/take-1.mp4"))
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentLength, Is.EqualTo(expected.Length));
            Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.EqualTo(expected));
        }

        foreach (var (range, from, toInclusive) in new[]
        {
            ("bytes=0-511", 0L, 511L),
            ("bytes=1000-2000", 1000L, 2000L),
            ("bytes=65536-", 65536L, (long)expected.Length - 1),
        })
        {
            var length = toInclusive - from + 1;
            var slice = expected.AsSpan((int)from, (int)length).ToArray();

            using var request = new HttpRequestMessage(HttpMethod.Get, "/media/sample/take-1.mp4");
            request.Headers.TryAddWithoutValidation("Range", range);
            using var response = await client.SendAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.PartialContent));
            Assert.That(response.Content.Headers.ContentLength, Is.EqualTo(length));
            Assert.That(response.Content.Headers.ContentRange?.ToString(), Is.EqualTo($"bytes {from}-{toInclusive}/{expected.Length}"));
            Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.EqualTo(slice));
        }
    }

    [TestCase("Development")]
    [TestCase("Production")]
    public async Task Sample_jpeg_serves_exact_bytes_in_every_environment(string environment)
    {
        using var app = new TestApp(environment: environment);
        using var client = SignedOutClient(app);
        var webRoot = app.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath;
        var expected = await File.ReadAllBytesAsync(Path.Combine(webRoot, "media", "sample", "take-1.jpg"));
        Assert.That(expected, Is.Not.Empty);

        using var response = await client.GetAsync("/media/sample/take-1.jpg");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("image/jpeg"));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.EqualTo(expected));
    }

    // Regression: an unmatched /media path fell through to the auth fallback and answered 302 to
    // /Account/SignIn, so a missing poster looked like a sign-in problem instead of a 404.
    [TestCase("Development")]
    [TestCase("Production")]
    public async Task Missing_sample_media_returns_404_not_sign_in_redirect_in_every_environment(string environment)
    {
        using var app = new TestApp(environment: environment);
        using var client = SignedOutClient(app);

        foreach (var path in new[]
        {
            "/media/sample/cuts/nonexistent.jpg",
            "/media/sample/cuts/cut-d1kept-d2removed.jpg",
        })
        {
            using var response = await client.GetAsync(path);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(response.StatusCode, Is.Not.EqualTo(HttpStatusCode.Redirect));
        }
    }

    [TestCase("Development")]
    [TestCase("Production")]
    public async Task Media_traversal_never_serves_files_outside_the_web_root(string environment)
    {
        // Arrange
        using var app = new TestApp(environment: environment);
        using var client = SignedOutClient(app);

        // Act
        // HttpClient/TestHost normalize a literal "/media/../Program.cs" (or an exact encoded
        // ".." segment) to "/Program.cs" before the app sees it, so the traversal is sent as one
        // encoded segment ("%2e%2e%2f" = "../"), which decodes server-side to the same path.
        using var response = await client.GetAsync("/media/%2e%2e%2fProgram.cs");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("Development")]
    [TestCase("Production")]
    public async Task Owner_routes_still_require_sign_in_and_private_storage_is_never_served(string environment)
    {
        using var app = new TestApp(environment: environment);
        using var client = SignedOutClient(app);

        foreach (var path in new[] { "/Projects", "/Setup" })
        {
            using var response = await client.GetAsync(path);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            var location = response.Headers.Location!;
            Assert.That(location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString, Is.EqualTo("/Account/SignIn"));
        }

        using var storage = await client.GetAsync("/App_Data/originals");
        Assert.That(storage.StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));
    }

    static HttpClient SignedOutClient(TestApp app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static async Task AssertAsset(HttpClient client, string path, string expectedContentType)
    {
        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.That(bytes.Length > 0, Is.True, $"{path} returned an empty body.");
        Assert.That(response.Content.Headers.ContentType?.ToString(), Does.Contain(expectedContentType));
    }
}
