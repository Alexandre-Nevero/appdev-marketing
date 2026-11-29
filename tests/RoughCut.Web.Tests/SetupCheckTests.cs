using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// PRD §6.1/§6.3 Setup screen: tool and model readiness, unsupported versions, manual mode (FRD §5.1).
public sealed class SetupCheckTests : IDisposable
{
    readonly SqliteConnection connection = new("Data Source=:memory:");
    readonly string folder = Directory.CreateTempSubdirectory("roughcut-setup-").FullName;

    public SetupCheckTests()
    {
        connection.Open();
        using var db = NewDb();
        db.Database.Migrate();
    }

    public void Dispose()
    {
        connection.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    RoughCutDb NewDb() => new(new DbContextOptionsBuilder<RoughCutDb>().UseSqlite(connection).Options);

    async Task<SetupScreen> Check(LocalToolsOptions tools)
    {
        using var db = NewDb();
        return await new SetupCheck(Options.Create(tools), db).CheckAsync();
    }

    static Tool Row(SetupScreen screen, string name) => Assert.Single(screen.Tools, t => t.Name == name);

    // --- FFmpeg version rules (pure, no tools needed) ---

    [Theory]
    [InlineData("ffmpeg version 9.1-full_build-www.gyan.dev Copyright (c) 2000-2026", "ffprobe version 9.1-full_build-www.gyan.dev", "Version 9.1, with FFprobe 9.1.")]
    [InlineData("ffmpeg version n6.1.1 Copyright (c) 2000-2023", "ffprobe version n6.1.1", "Version 6.1, with FFprobe 6.1.")]
    public void FFmpeg_6_or_later_is_ready(string ffmpeg, string ffprobe, string detail)
    {
        var row = SetupCheck.FfmpegRow(ffmpeg, ffprobe);

        Assert.Equal(("FFmpeg", ToolState.Ready, detail), (row.Name, row.State, row.Detail));
    }

    [Fact]
    public void An_older_FFmpeg_is_unsupported()
    {
        var row = SetupCheck.FfmpegRow("ffmpeg version 4.4.2-0ubuntu0.22.04.1", "ffprobe version 4.4.2-0ubuntu0.22.04.1");

        Assert.Equal(ToolState.Unsupported, row.State);
        Assert.Equal("Version 4.4 found. Cutlist needs FFmpeg 6.0 or later.", row.Detail);
    }

    [Fact]
    public void An_FFmpeg_whose_version_cannot_be_read_is_unsupported()
    {
        var row = SetupCheck.FfmpegRow("ffmpeg version 2024-11-25-git-04ce01df0b-full_build", "ffprobe version 2024-11-25-git");

        Assert.Equal(ToolState.Unsupported, row.State);
        Assert.Contains("could not be read", row.Detail);
    }

    [Theory]
    [InlineData(null, "ffprobe version 9.1")]
    [InlineData("ffmpeg version 9.1", null)]
    public void FFmpeg_without_both_ffmpeg_and_ffprobe_is_missing(string? ffmpeg, string? ffprobe)
    {
        Assert.Equal(ToolState.Missing, SetupCheck.FfmpegRow(ffmpeg, ffprobe).State);
    }

    // --- whisper.cpp ---

    [Fact]
    public void Whisper_reports_its_version_when_ready()
    {
        var row = SetupCheck.WhisperRow("whisper.cpp version: 1.9.5");

        Assert.Equal(("whisper.cpp", ToolState.Ready, "Version 1.9.5."), (row.Name, row.State, row.Detail));
    }

    [Fact]
    public void Missing_whisper_says_manual_review_still_works()
    {
        var row = SetupCheck.WhisperRow(null);

        Assert.Equal(ToolState.Missing, row.State);
        Assert.Contains("manual review still works", row.Detail);
    }

    // --- Speech model checksum ---

    string Model(string content)
    {
        var path = Path.Combine(folder, "ggml-test.bin");
        File.WriteAllText(path, content);
        return path;
    }

    static string Sha256Of(string content) => Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)));

    [Fact]
    public async Task A_model_with_the_recorded_checksum_is_ready()
    {
        var screen = await Check(new() { WhisperModelPath = Model("model bytes"), WhisperModelSha256 = Sha256Of("model bytes") });

        var row = Row(screen, "Speech model");
        Assert.Equal((ToolState.Ready, "Checksum verified."), (row.State, row.Detail));
        Assert.StartsWith("ggml-test.bin", row.Role);
    }

    [Fact]
    public async Task A_model_whose_checksum_differs_is_unsupported()
    {
        var screen = await Check(new() { WhisperModelPath = Model("changed bytes"), WhisperModelSha256 = Sha256Of("model bytes") });

        var row = Row(screen, "Speech model");
        Assert.Equal(ToolState.Unsupported, row.State);
        Assert.Contains("does not match", row.Detail);
    }

    [Fact]
    public async Task A_model_without_a_recorded_checksum_cannot_be_verified()
    {
        var screen = await Check(new() { WhisperModelPath = Model("model bytes") });

        Assert.Equal(ToolState.Unsupported, Row(screen, "Speech model").State);
    }

    [Fact]
    public async Task A_missing_model_is_missing()
    {
        var screen = await Check(new() { WhisperModelPath = Path.Combine(folder, "nowhere.bin"), WhisperModelSha256 = Sha256Of("x") });

        Assert.Equal(ToolState.Missing, Row(screen, "Speech model").State);
    }

    // --- The whole screen ---

    [Fact]
    public async Task With_nothing_configured_everything_is_missing_and_there_is_no_manual_mode()
    {
        var screen = await Check(new());

        Assert.All(screen.Tools, t => Assert.Equal(ToolState.Missing, t.State));
        Assert.Equal(["FFmpeg", "whisper.cpp", "Speech model"], screen.Tools.Select(t => t.Name));
        Assert.False(screen.ManualMode);   // without FFmpeg nothing can be imported at all
    }

    [Fact]
    [Trait("Category", "RealMedia")]
    public async Task Real_FFmpeg_without_transcription_means_manual_mode()
    {
        var screen = await Check(new() { FfmpegPath = TestTools.Ffmpeg(), FfprobePath = TestTools.Ffprobe() });

        var ffmpeg = Row(screen, "FFmpeg");
        Assert.Equal(ToolState.Ready, ffmpeg.State);
        Assert.StartsWith("Version ", ffmpeg.Detail);
        Assert.Equal(ToolState.Missing, Row(screen, "whisper.cpp").State);
        Assert.True(screen.ManualMode);   // US-003: manual review and export still work without ASR
    }

    [Fact]
    public async Task The_owner_is_shown_once_the_account_exists()
    {
        Assert.Null((await Check(new())).Owner);
        using (var db = NewDb())
        {
            db.Users.Add(new IdentityUser { UserName = "owner@example.com", Email = "owner@example.com" });
            db.SaveChanges();
        }

        Assert.Equal("owner@example.com", (await Check(new())).Owner);
    }

    [Fact]
    public void The_shared_settings_record_the_official_base_model_checksum()
    {
        using var app = new TestApp();

        var configured = app.Services.GetRequiredService<IConfiguration>()["LocalTools:WhisperModelSha256"];

        // SHA-256 of ggml-base.bin from huggingface.co/ggerganov/whisper.cpp, as downloaded in setup.
        Assert.Equal("60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe", configured);
    }

    [Fact]
    public void The_app_provides_the_setup_check()
    {
        using var app = new TestApp();
        using var scope = app.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<SetupCheck>());
    }
}
