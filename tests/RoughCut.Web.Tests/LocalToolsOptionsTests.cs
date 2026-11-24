using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

// FRD §5.1/§5.3: native tools and the model come from trusted, configured paths, never from guessing.
public sealed class LocalToolsOptionsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public void Tool_and_model_paths_are_read_from_the_LocalTools_section()
    {
        var app = factory.WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Test");
            b.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["LocalTools:FfmpegPath"] = @"C:\tools\ffmpeg\bin\ffmpeg.exe",
                ["LocalTools:FfprobePath"] = @"C:\tools\ffmpeg\bin\ffprobe.exe",
                ["LocalTools:WhisperCliPath"] = @"C:\tools\whisper\whisper-cli.exe",
                ["LocalTools:WhisperModelPath"] = @"C:\tools\models\ggml-base.bin",
            }));
        });

        var tools = app.Services.GetRequiredService<IOptions<LocalToolsOptions>>().Value;

        Assert.Equal(@"C:\tools\ffmpeg\bin\ffmpeg.exe", tools.FfmpegPath);
        Assert.Equal(@"C:\tools\ffmpeg\bin\ffprobe.exe", tools.FfprobePath);
        Assert.Equal(@"C:\tools\whisper\whisper-cli.exe", tools.WhisperCliPath);
        Assert.Equal(@"C:\tools\models\ggml-base.bin", tools.WhisperModelPath);
    }

    [Fact]
    public void Shared_settings_leave_every_path_unset_so_nothing_falls_back_to_PATH()
    {
        // "Test" skips Development user secrets, so only the committed appsettings files apply.
        var app = factory.WithWebHostBuilder(b => b.UseEnvironment("Test"));

        var tools = app.Services.GetRequiredService<IOptions<LocalToolsOptions>>().Value;

        Assert.Null(tools.FfmpegPath);
        Assert.Null(tools.FfprobePath);
        Assert.Null(tools.WhisperCliPath);
        Assert.Null(tools.WhisperModelPath);
    }
}
