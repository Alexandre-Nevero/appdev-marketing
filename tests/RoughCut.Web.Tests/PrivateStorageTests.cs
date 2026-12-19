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

    [Test]
    public void A_relative_root_is_resolved_against_the_content_root()
    {
        // Act
        var storage = new PrivateStorage("App_Data", contentRoot: app, webRoot: WebRoot);

        // Assert
        Assert.That(storage.Root, Is.EqualTo(Path.Combine(app, "App_Data")));
    }

    [TestCase("wwwroot")]
    [TestCase("wwwroot/uploads")]
    [TestCase("App_Data/../wwwroot/uploads")]
    [TestCase("WWWROOT/uploads")]
    public void A_root_inside_the_public_web_root_is_refused(string root)
    {
        Assert.Throws<InvalidOperationException>(() => new PrivateStorage(root, contentRoot: app, webRoot: WebRoot));
    }

    // Regression: with no web root (app not run from the project/publish directory), the check
    // below used to throw an opaque argument error instead of saying what was wrong.
    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void A_missing_web_root_is_refused_with_content_root_guidance(string? webRoot)
    {
        // Act
        var ex = Assert.Throws<InvalidOperationException>(
            () => new PrivateStorage("App_Data", contentRoot: app, webRoot: webRoot!));

        // Assert
        Assert.That(ex.Message, Does.Contain("web root").IgnoreCase);
        Assert.That(ex.Message, Does.Contain("content root").IgnoreCase);
    }

    [Test]
    public void A_folder_that_only_starts_with_the_web_root_name_is_allowed()
    {
        // Act
        var storage = new PrivateStorage("wwwroot-private", contentRoot: app, webRoot: WebRoot);

        // Assert
        Assert.That(storage.Root, Is.EqualTo(Path.Combine(app, "wwwroot-private")));
    }

    [Test]
    public void Staging_files_get_unique_generated_names_inside_the_staging_folder()
    {
        // Arrange
        var storage = new PrivateStorage("App_Data", contentRoot: app, webRoot: WebRoot);
        var staging = Path.Combine(app, "App_Data", "staging");

        // Act
        var first = storage.NewStagingFile();
        var second = storage.NewStagingFile();

        // Assert
        Assert.That(second, Is.Not.EqualTo(first));
        Assert.That(Path.GetDirectoryName(first), Is.EqualTo(staging));
        Assert.That(Directory.Exists(staging), Is.True);
        Assert.That(File.Exists(first), Is.False); // only the name is reserved; the upload writes the file
    }

    [Test]
    public void The_app_uses_App_Data_under_its_content_root_by_default()
    {
        // Arrange
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Test")
            // The real default root: no job worker, so nothing runs against App_Data or its database.
            .ConfigureServices(s => s.Remove(s.Single(d => d.ImplementationType == typeof(RoughCut.Web.Jobs.JobWorker)))));

        // Act
        var storage = factory.Services.GetRequiredService<PrivateStorage>();
        var env = factory.Services.GetRequiredService<IWebHostEnvironment>();

        // Assert
        Assert.That(storage.Root, Is.EqualTo(Path.Combine(env.ContentRootPath, "App_Data")));
    }
}
