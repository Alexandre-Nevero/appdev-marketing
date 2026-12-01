using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

// Regression: a browser sends "Accept-Encoding: gzip, deflate, br", so MapStaticAssets picks the
// compressed .gz endpoint from the static web assets manifest. Outside Development the manifest was
// not loaded, the .gz file could not be found, and the response was 200 OK with zero bytes and no
// content type. Every environment must serve the full bytes.
public sealed class StaticAssetTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Gzipped_static_assets_serve_full_bytes_in_every_environment(string environment)
    {
        using var app = new TestApp(environment: environment);
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Encoding", "gzip, deflate, br");

        await AssertAsset(client, "/css/site.css", "text/css");
        await AssertAsset(client, "/favicon.svg", "image/svg+xml");
    }

    static async Task AssertAsset(HttpClient client, string path, string expectedContentType)
    {
        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.Length > 0, $"{path} returned an empty body.");
        Assert.Contains(expectedContentType, response.Content.Headers.ContentType?.ToString());
    }
}
