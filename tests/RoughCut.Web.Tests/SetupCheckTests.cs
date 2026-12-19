using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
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
    readonly TestDb database = new();
    readonly string folder = Directory.CreateTempSubdirectory("roughcut-setup-").FullName;

    public SetupCheckTests()
    {
        using var db = NewDb();
        db.Database.Migrate();
    }

    public void Dispose()
    {
        database.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    ApplicationDbContext NewDb() => database.NewDb();

    async Task<SetupScreen> Check(LocalToolsOptions tools)
    {
        using var db = NewDb();
        return await new SetupCheck(Options.Create(tools), db).CheckAsync();
    }

    static Tool Row(SetupScreen screen, string name) => Expect.Single(screen.Tools, t => t.Name == name);

    [Test]
    public void The_nav_sees_a_missing_tool_only_when_a_file_is_not_there()
    {
        string Touch(string name) { var path = Path.Combine(folder, name); File.WriteAllText(path, ""); return path; }
        var tools = new LocalToolsOptions
        {
            FfmpegPath = Touch("ffmpeg"), FfprobePath = Touch("ffprobe"),
            WhisperCliPath = Touch("whisper-cli"), WhisperModelPath = Touch("ggml-base.bin"),
        };

        Assert.That(SetupCheck.AnyMissing(tools), Is.False);
        tools.WhisperModelPath = Path.Combine(folder, "not-downloaded.bin");
        Assert.That(SetupCheck.AnyMissing(tools), Is.True);
        tools.WhisperModelPath = null;
        Assert.That(SetupCheck.AnyMissing(tools), Is.True);
    }

    [Test]
    [Category("RealMedia")]
    public async Task FFmpeg_found_on_PATH_says_where_it_was_found()
    {
        var screen = await Check(new LocalToolsOptions
        {
            FfmpegPath = TestTools.Ffmpeg(), FfprobePath = TestTools.Ffprobe(), FfmpegFromPath = true, FfprobeFromPath = true,
        });

        var row = Row(screen, "FFmpeg");
        Assert.That(row.State, Is.EqualTo(ToolState.Ready));
        Assert.That(row.Detail, Does.EndWith(" Found on PATH: " + TestTools.Ffmpeg()));
    }

    // --- FFmpeg version rules (pure, no tools needed) ---

    [TestCase("ffmpeg version 9.1-full_build-www.gyan.dev Copyright (c) 2000-2026", "ffprobe version 9.1-full_build-www.gyan.dev", "Version 9.1, with FFprobe 9.1.")]
    [TestCase("ffmpeg version n6.1.1 Copyright (c) 2000-2023", "ffprobe version n6.1.1", "Version 6.1, with FFprobe 6.1.")]
    public void FFmpeg_6_or_later_is_ready(string ffmpeg, string ffprobe, string detail)
    {
        // Act
        var row = SetupCheck.FfmpegRow(ffmpeg, ffprobe);

        // Assert
        Assert.That((row.Name, row.State, row.Detail), Is.EqualTo(("FFmpeg", ToolState.Ready, detail)));
    }

    [Test]
    public void An_older_FFmpeg_is_unsupported()
    {
        // Act
        var row = SetupCheck.FfmpegRow("ffmpeg version 4.4.2-0ubuntu0.22.04.1", "ffprobe version 4.4.2-0ubuntu0.22.04.1");

        // Assert
        Assert.That(row.State, Is.EqualTo(ToolState.Unsupported));
        Assert.That(row.Detail, Is.EqualTo("Version 4.4 found. Cutlist needs FFmpeg 6.0 or later."));
    }

    [Test]
    public void An_FFmpeg_whose_version_cannot_be_read_is_unsupported()
    {
        // Act
        var row = SetupCheck.FfmpegRow("ffmpeg version 2024-11-25-git-04ce01df0b-full_build", "ffprobe version 2024-11-25-git");

        // Assert
        Assert.That(row.State, Is.EqualTo(ToolState.Unsupported));
        Assert.That(row.Detail, Does.Contain("could not be read"));
    }

    [TestCase(null, "ffprobe version 9.1")]
    [TestCase("ffmpeg version 9.1", null)]
    public void FFmpeg_without_both_ffmpeg_and_ffprobe_is_missing(string? ffmpeg, string? ffprobe)
    {
        Assert.That(SetupCheck.FfmpegRow(ffmpeg, ffprobe).State, Is.EqualTo(ToolState.Missing));
    }

    // --- whisper.cpp ---

    [Test]
    public void Whisper_reports_its_version_when_ready()
    {
        // Act
        var row = SetupCheck.WhisperRow("whisper.cpp version: 1.9.5");

        // Assert
        Assert.That((row.Name, row.State, row.Detail), Is.EqualTo(("whisper.cpp", ToolState.Ready, "Version 1.9.5.")));
    }

    [Test]
    public void Missing_whisper_says_manual_review_still_works()
    {
        // Act
        var row = SetupCheck.WhisperRow(null);

        // Assert
        Assert.That(row.State, Is.EqualTo(ToolState.Missing));
        Assert.That(row.Detail, Does.Contain("manual review still works"));
    }

    // --- Speech model checksum ---

    string Model(string content)
    {
        var path = Path.Combine(folder, "ggml-test.bin");
        File.WriteAllText(path, content);
        return path;
    }

    static string Sha256Of(string content) => Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)));

    [Test]
    public async Task A_model_with_the_recorded_checksum_is_ready()
    {
        var screen = await Check(new() { WhisperModelPath = Model("model bytes"), WhisperModelSha256 = Sha256Of("model bytes") });

        var row = Row(screen, "Speech model");
        Assert.That((row.State, row.Detail), Is.EqualTo((ToolState.Ready, "Checksum verified.")));
        Assert.That(row.Role, Does.StartWith("ggml-test.bin"));
    }

    [Test]
    public async Task A_model_whose_checksum_differs_is_unsupported()
    {
        var screen = await Check(new() { WhisperModelPath = Model("changed bytes"), WhisperModelSha256 = Sha256Of("model bytes") });

        var row = Row(screen, "Speech model");
        Assert.That(row.State, Is.EqualTo(ToolState.Unsupported));
        Assert.That(row.Detail, Does.Contain("does not match"));
    }

    [Test]
    public async Task A_model_without_a_recorded_checksum_cannot_be_verified()
    {
        // Act
        var screen = await Check(new() { WhisperModelPath = Model("model bytes") });

        // Assert
        Assert.That(Row(screen, "Speech model").State, Is.EqualTo(ToolState.Unsupported));
    }

    [Test]
    public async Task A_missing_model_is_missing()
    {
        // Act
        var screen = await Check(new() { WhisperModelPath = Path.Combine(folder, "nowhere.bin"), WhisperModelSha256 = Sha256Of("x") });

        // Assert
        Assert.That(Row(screen, "Speech model").State, Is.EqualTo(ToolState.Missing));
    }

    // --- The whole screen ---

    [Test]
    public async Task With_nothing_configured_everything_is_missing_and_there_is_no_manual_mode()
    {
        // Act
        var screen = await Check(new());

        // Assert
        Expect.Each(screen.Tools, t => Assert.That(t.State, Is.EqualTo(ToolState.Missing)));
        Assert.That(screen.Tools.Select(t => t.Name), Is.EqualTo(["FFmpeg", "whisper.cpp", "Speech model"]));
        Assert.That(screen.ManualMode, Is.False);   // without FFmpeg nothing can be imported at all
    }

    [Test]
    [Category("RealMedia")]
    public async Task Real_FFmpeg_without_transcription_means_manual_mode()
    {
        var screen = await Check(new() { FfmpegPath = TestTools.Ffmpeg(), FfprobePath = TestTools.Ffprobe() });

        var ffmpeg = Row(screen, "FFmpeg");
        Assert.That(ffmpeg.State, Is.EqualTo(ToolState.Ready));
        Assert.That(ffmpeg.Detail, Does.StartWith("Version "));
        Assert.That(Row(screen, "whisper.cpp").State, Is.EqualTo(ToolState.Missing));
        Assert.That(screen.ManualMode, Is.True);   // US-003: manual review and export still work without ASR
    }

    [Test]
    public async Task The_owner_is_shown_once_the_account_exists()
    {
        Assert.That((await Check(new())).Owner, Is.Null);
        using (var db = NewDb())
        {
            db.Users.Add(new IdentityUser { UserName = "owner@example.com", Email = "owner@example.com" });
            db.SaveChanges();
        }

        Assert.That((await Check(new())).Owner, Is.EqualTo("owner@example.com"));
    }

    [Test]
    public void The_shared_settings_record_the_official_base_model_checksum()
    {
        // Arrange
        using var app = new TestApp();

        // Act
        var configured = app.Services.GetRequiredService<IConfiguration>()["LocalTools:WhisperModelSha256"];

        // Assert
        // SHA-256 of ggml-base.bin from huggingface.co/ggerganov/whisper.cpp, as downloaded in setup.
        Assert.That(configured, Is.EqualTo("60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"));
    }

    [Test]
    public void The_app_provides_the_setup_check()
    {
        using var app = new TestApp();
        using var scope = app.Services.CreateScope();

        Assert.That(scope.ServiceProvider.GetRequiredService<SetupCheck>(), Is.Not.Null);
    }
}
