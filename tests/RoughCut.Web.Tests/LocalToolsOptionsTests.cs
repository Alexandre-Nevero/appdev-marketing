using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

public sealed class LocalToolsOptionsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public void Paths_are_read_from_the_LocalTools_section()
    {
        var app = factory.WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Test");
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["LocalTools:FfprobePath"] = @"C:\tools\ffprobe.exe",
                ["LocalTools:WhisperModelPath"] = @"C:\models\ggml-base.bin",
            }));
        });

        var tools = app.Services.GetRequiredService<IOptions<LocalToolsOptions>>().Value;

        Assert.Equal(@"C:\tools\ffprobe.exe", tools.FfprobePath);
        Assert.Equal(@"C:\models\ggml-base.bin", tools.WhisperModelPath);
    }

    [Fact]
    public void Shared_settings_leave_paths_unset()
    {
        var app = factory.WithWebHostBuilder(b => b.UseEnvironment("Test"));

        var tools = app.Services.GetRequiredService<IOptions<LocalToolsOptions>>().Value;

        Assert.Null(tools.FfmpegPath);
        Assert.Null(tools.FfprobePath);
        Assert.Null(tools.WhisperCliPath);
        Assert.Null(tools.WhisperModelPath);
    }
}
