using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

public sealed class PrivateStorageTests : IDisposable
{
    // Each test gets its own throwaway folder that acts as the app's content root.
    readonly string app = Directory.CreateTempSubdirectory("roughcut-storage-").FullName;
    string WebRoot => Path.Combine(app, "wwwroot");

    public void Dispose() => Directory.Delete(app, recursive: true);

    [Fact]
    public void A_relative_root_is_resolved_against_the_content_root()
    {
        var storage = new PrivateStorage("App_Data", contentRoot: app, webRoot: WebRoot);

        Assert.Equal(Path.Combine(app, "App_Data"), storage.Root);
    }

    [Theory]
    [InlineData("wwwroot")]
    [InlineData("wwwroot/uploads")]
    [InlineData("App_Data/../wwwroot/uploads")]
    [InlineData("WWWROOT/uploads")]
    public void A_root_inside_the_public_web_root_is_refused(string root)
    {
        Assert.Throws<InvalidOperationException>(() => new PrivateStorage(root, contentRoot: app, webRoot: WebRoot));
    }

    [Fact]
    public void A_folder_that_only_starts_with_the_web_root_name_is_allowed()
    {
        var storage = new PrivateStorage("wwwroot-private", contentRoot: app, webRoot: WebRoot);

        Assert.Equal(Path.Combine(app, "wwwroot-private"), storage.Root);
    }

    [Fact]
    public void Staging_files_get_unique_generated_names_inside_the_staging_folder()
    {
        var storage = new PrivateStorage("App_Data", contentRoot: app, webRoot: WebRoot);
        var staging = Path.Combine(app, "App_Data", "staging");

        var first = storage.NewStagingFile();
        var second = storage.NewStagingFile();

        Assert.NotEqual(first, second);
        Assert.Equal(staging, Path.GetDirectoryName(first));
        Assert.True(Directory.Exists(staging));
        Assert.False(File.Exists(first)); // only the name is reserved; the upload writes the file
    }

    [Fact]
    public void The_app_uses_App_Data_under_its_content_root_by_default()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Test"));

        var storage = factory.Services.GetRequiredService<PrivateStorage>();
        var env = factory.Services.GetRequiredService<IWebHostEnvironment>();

        Assert.Equal(Path.Combine(env.ContentRootPath, "App_Data"), storage.Root);
    }
}
