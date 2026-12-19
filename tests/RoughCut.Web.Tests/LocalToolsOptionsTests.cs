using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

public sealed class LocalToolsOptionsTests : IDisposable
{
    readonly TestApp factory = new();   // its own temporary storage, never App_Data

    public void Dispose() => factory.Dispose();

    [Test]
    public void Paths_are_read_from_the_LocalTools_section()
    {
        // Arrange
        var app = factory.WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Test");
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["LocalTools:FfprobePath"] = @"C:\tools\ffprobe.exe",
                ["LocalTools:WhisperModelPath"] = @"C:\models\ggml-base.bin",
            }));
        });

        // Act
        var tools = app.Services.GetRequiredService<IOptions<LocalToolsOptions>>().Value;

        // Assert
        Assert.That(tools.FfprobePath, Is.EqualTo(@"C:\tools\ffprobe.exe"));
        Assert.That(tools.WhisperModelPath, Is.EqualTo(@"C:\models\ggml-base.bin"));
    }

    [Test]
    public void Shared_settings_leave_paths_unset()
    {
        // Arrange
        var app = factory.WithWebHostBuilder(b => b.UseEnvironment("Test"));

        // Act
        var tools = app.Services.GetRequiredService<IOptions<LocalToolsOptions>>().Value;

        // Assert
        Assert.That(tools.FfmpegPath, Is.Null);
        Assert.That(tools.FfprobePath, Is.Null);
        Assert.That(tools.WhisperCliPath, Is.Null);
        Assert.That(tools.WhisperModelPath, Is.Null);
    }
}
