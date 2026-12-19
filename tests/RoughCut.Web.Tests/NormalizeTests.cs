using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// Step 2 (F-001, Q:input, Q:jobs): probe colour/bit-depth parsing, tested-list import check, queued
// NormalizeHandler, StartupCleanup & ProjectDeletion for OriginalPath, and export honesty.
public sealed class NormalizeTests : IDisposable
{
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    readonly TestDb database = new();
    readonly string app = Directory.CreateTempSubdirectory("roughcut-norm-").FullName;
    readonly PrivateStorage storage;

    public NormalizeTests()
    {
        storage = new PrivateStorage("App_Data", contentRoot: app, webRoot: Path.Combine(app, "wwwroot"));
        using var db = NewDb();
        db.Database.Migrate();
        db.Users.Add(new IdentityUser { Id = "owner-1", UserName = "owner", NormalizedUserName = "OWNER" });
        db.SaveChanges();
    }

    public void Dispose()
    {
        database.Dispose();
        Directory.Delete(app, recursive: true);
    }

    ApplicationDbContext NewDb() => database.NewDb();

    static long[] Frames(int count, long gap) => [.. Enumerable.Range(0, count).Select(i => i * gap)];

    static ProbeReport BaseReport(ProbedStream? videoOverride = null) => new(Bytes: 100_000, DurationMs: 2_000,
    [
        videoOverride ?? new ProbedStream("video", "h264") { Width = 1920, Height = 1080, PixFmt = "yuv420p", BitsPerRawSample = 8 },
        new ProbedStream("audio", "aac"),
    ])
    {
        TimeBaseDen = 15_360,
        VideoFramePts = Frames(60, gap: 512),
        FormatName = "mov,mp4,m4a,3gp,3g2,mj2",
        MajorBrand = "isom",
        CompatibleBrands = "isomiso2avc1mp41",
    };

    // ---- MediaProbe.Parse colour & bit-depth parsing tests (R3-2) ----

    static string ProbeJson(string extraVideoFields) => $$"""
        {
          "format": {
            "size": "12345",
            "duration": "2.000000",
            "format_name": "mov,mp4,m4a,3gp,3g2,mj2",
            "tags": { "major_brand": "isom", "compatible_brands": "isomiso2avc1mp41" }
          },
          "streams": [
            {
              "index": 0, "codec_type": "video", "codec_name": "hevc",
              "width": 1920, "height": 1080, "time_base": "1/15360", "start_pts": 0
              {{extraVideoFields}}
            },
            { "index": 1, "codec_type": "audio", "codec_name": "aac", "start_pts": 0 }
          ],
          "packets": [
            { "stream_index": 0, "pts": 0 },
            { "stream_index": 0, "pts": 512 }
          ]
        }
        """;

    [Test]
    public void MediaProbe_parses_hlg_pq_10bit_bt601_and_untagged_streams()
    {
        var hlg = MediaProbe.Parse(ProbeJson("""
            , "pix_fmt": "yuv420p10le", "bits_per_raw_sample": "10",
              "color_transfer": "arib-std-b67", "color_primaries": "bt2020", "color_space": "bt2020nc", "color_range": "tv"
            """))!.Streams[0];
        Assert.That((hlg.PixFmt, hlg.BitsPerRawSample, hlg.ColorTransfer, hlg.ColorPrimaries, hlg.ColorSpace, hlg.ColorRange),
            Is.EqualTo(("yuv420p10le", 10, "arib-std-b67", "bt2020", "bt2020nc", "tv")));

        var pq = MediaProbe.Parse(ProbeJson("""
            , "pix_fmt": "yuv420p10le", "bits_per_raw_sample": "10",
              "color_transfer": "smpte2084", "color_primaries": "bt2020", "color_space": "bt2020nc", "color_range": "tv"
            """))!.Streams[0];
        Assert.That(pq.ColorTransfer, Is.EqualTo("smpte2084"));

        var tenBit = MediaProbe.Parse(ProbeJson("""
            , "pix_fmt": "yuv420p10le", "bits_per_raw_sample": "10"
            """))!.Streams[0];
        Assert.That((tenBit.PixFmt, tenBit.BitsPerRawSample), Is.EqualTo(("yuv420p10le", 10)));

        var bt601 = MediaProbe.Parse(ProbeJson("""
            , "pix_fmt": "yuv420p", "bits_per_raw_sample": "8",
              "color_transfer": "smpte170m", "color_primaries": "smpte170m", "color_space": "smpte170m", "color_range": "tv"
            """))!.Streams[0];
        Assert.That((bt601.ColorSpace, bt601.ColorRange), Is.EqualTo(("smpte170m", "tv")));

        var untagged = MediaProbe.Parse(ProbeJson(""))!.Streams[0];
        Assert.That((untagged.PixFmt, untagged.BitsPerRawSample, untagged.ColorTransfer, untagged.ColorSpace),
            Is.EqualTo(((string?)null, (int?)null, (string?)null, (string?)null)));
    }

    // ---- MediaFormat.CheckImport unit tests (R3-1) ----

    [Test]
    public void Canonical_bt709_and_untagged_30fps_h264_take_the_fast_path()
    {
        Assert.That(MediaFormat.CheckImport(BaseReport()).Decision, Is.EqualTo(ImportDecision.FastPath));
        Assert.That(MediaFormat.CheckImport(BaseReport(new ProbedStream("video", "h264")
        {
            Width = 1920, Height = 1080, PixFmt = "yuv420p", BitsPerRawSample = 8, ColorSpace = "bt709", ColorRange = "tv",
        })).Decision, Is.EqualTo(ImportDecision.FastPath));
    }

    [TestCase("smpte170m")]
    [TestCase("bt470bg")]
    public void A_30fps_h264_bt601_clip_is_normalized_not_fast_pathed(string space)
    {
        var report = BaseReport(new ProbedStream("video", "h264")
        {
            Width = 1920, Height = 1080, PixFmt = "yuv420p", BitsPerRawSample = 8, ColorSpace = space, ColorRange = "tv",
        });
        var check = MediaFormat.CheckImport(report);
        Assert.That(check.Decision, Is.EqualTo(ImportDecision.NeedsNormalize));
        Assert.That(check.Original!.NeedsBt601To709, Is.True);
    }

    [TestCase("arib-std-b67", "yuv420p10le", 10, "bt2020nc")]
    [TestCase("smpte2084", "yuv420p10le", 10, "bt2020nc")]
    [TestCase(null, "yuv420p10le", 10, null)]
    [TestCase(null, "yuv420p", 10, null)]
    [TestCase(null, "yuv420p", 8, "bt2020nc")]
    public void Hdr_and_high_bit_depth_streams_are_rejected_with_plain_reason(
        string? transfer, string? pixFmt, int? bits, string? space)
    {
        var report = BaseReport(new ProbedStream("video", "h264")
        {
            Width = 1920, Height = 1080, PixFmt = pixFmt, BitsPerRawSample = bits, ColorTransfer = transfer, ColorSpace = space,
        });
        var check = MediaFormat.CheckImport(report);
        Assert.That(check.Decision, Is.EqualTo(ImportDecision.Rejected));
        Assert.That(check.Rejection, Does.Contain("Turn off HDR video in your camera settings, then record again."));
    }

    [Test]
    public void Tested_list_accepts_hevc_mov_4k_rotated_60fps_and_extra_data_tracks()
    {
        var report = new ProbeReport(Bytes: 200_000, DurationMs: 2_000,
        [
            new ProbedStream("video", "hevc") { Width = 3840, Height = 2160, Rotation = 90, PixFmt = "yuv420p", BitsPerRawSample = 8 },
            new ProbedStream("audio", "aac"),
            new ProbedStream("data", "tmcd"),
        ])
        {
            TimeBaseDen = 60_000,
            VideoFramePts = Frames(120, gap: 1_000),
            FormatName = "mov,mp4,m4a,3gp,3g2,mj2",
            MajorBrand = "qt  ",
            CompatibleBrands = "qt  ",
        };
        var check = MediaFormat.CheckImport(report);
        Assert.That(check.Decision, Is.EqualTo(ImportDecision.NeedsNormalize));
        Assert.That(check.Original!.IsQuickTime, Is.True);
        Assert.That(check.Original.Summary, Does.Contain("HEVC"));
        Assert.That(check.Original.Summary, Does.Contain("rotated 90"));
    }

    // ---- Real-media NormalizeHandler, ImportService, Cleanup, Deletion & Export tests ----

    sealed class FixedDiskSpace(long freeBytes, long reserveBytes = 1_000) : DiskSpace(reserveBytes)
    {
        public override long FreeBytes(string path) => freeBytes;
    }

    static IOptions<LocalToolsOptions> RealTools() => Options.Create(new LocalToolsOptions
    {
        FfmpegPath = TestTools.Ffmpeg(),
        FfprobePath = TestTools.Ffprobe(),
    });

    async Task<(Guid ProjectId, JobOutcome Outcome)> ImportAndNormalizeAsync(string fixture)
    {
        var tools = RealTools();
        var probe = new MediaProbe(tools);
        Guid projectId;
        Guid jobId;
        using (var db = NewDb())
        {
            var import = new ImportService(db, storage, probe, new FixedDiskSpace(10_000_000_000));
            await using var stream = File.OpenRead(Path.Combine(Fixtures, fixture));
            var result = await import.ImportAsync("owner-1", "Clip " + fixture, true, fixture, stream);
            Assert.That(result.Errors, Is.Empty);
            projectId = result.ProjectId!.Value;
            Assert.That(db.Projects.Single(p => p.Id == projectId).State, Is.EqualTo(SourceState.Preparing));
            var job = Expect.Single(db.Jobs.Where(j => j.ProjectId == projectId && j.Type == JobType.Normalize));
            jobId = job.Id;
        }

        var services = new ServiceCollection()
            .AddScoped(_ => NewDb())
            .BuildServiceProvider();
        var handler = new NormalizeHandler(tools, storage, probe, new FixedDiskSpace(10_000_000_000),
            services.GetRequiredService<IServiceScopeFactory>());
        var log = new CappedLog();
        var outcome = await handler.RunAsync(new JobRun(jobId, projectId, 1, log, (_, _) => Task.CompletedTask), CancellationToken.None);
        if (outcome.Succeeded && outcome.Publish is not null)
        {
            using var db = NewDb();
            await outcome.Publish(db);
            await db.SaveChangesAsync();
        }
        return (projectId, outcome);
    }

    [Test]
    [Category("RealMedia")]
    [TestCase("hevc-portrait-vfr.mov", 180, 320)]
    [TestCase("fps-60.mp4", 320, 180)]
    [TestCase("fps-25.mp4", 320, 180)]
    [TestCase("bt601-30fps.mp4", 320, 180)]
    [TestCase("rotated-90.mp4", 180, 320)]
    [TestCase("start-offset.mp4", 320, 180)]
    public async Task Tested_list_fixtures_normalize_to_canonical_30fps_bt709_working_copy_leaving_original_untouched(
        string fixture, int expectedW, int expectedH)
    {
        var originalBytes = File.ReadAllBytes(Path.Combine(Fixtures, fixture));
        var (projectId, outcome) = await ImportAndNormalizeAsync(fixture);

        Assert.That(outcome.Succeeded, Is.True, outcome.Error);
        using var db = NewDb();
        var project = db.Projects.Single(p => p.Id == projectId);
        var source = db.Sources.Single(s => s.ProjectId == projectId);
        Assert.That(project.State, Is.EqualTo(SourceState.Ready));
        Assert.That(source.OriginalPath, Is.Not.Null);
        Assert.That(source.StoredPath, Is.Not.Null);
        Assert.That(source.StoredPath, Is.Not.EqualTo(source.OriginalPath));
        Assert.That(File.ReadAllBytes(source.OriginalPath!), Is.EqualTo(originalBytes));
        Assert.That(source.OriginalSha256, Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData(originalBytes))));
        Assert.That((source.VideoCodec, source.AudioCodec, source.FramesPerSecond, source.Width, source.Height),
            Is.EqualTo(("H.264", "AAC", 30, expectedW, expectedH)));

        var workingReport = await new MediaProbe(RealTools()).ProbeAsync(source.StoredPath!);
        Assert.That(workingReport, Is.Not.Null);
        Assert.That(MediaFormat.Check(workingReport!).Supported, Is.True);
        var video = workingReport!.Streams.First(s => s.Type == "video");
        Assert.That(video.ColorSpace, Is.EqualTo("bt709"));
        Assert.That(video.ColorRange, Is.EqualTo("tv"));
    }

    [Test]
    [Category("RealMedia")]
    public async Task Insufficient_disk_space_for_working_copy_refuses_import()
    {
        // Arrange
        using var db = NewDb();
        // 2-second clip needs ~2 MB for working copy + 1 KB reserve; offer only 500 KB.
        var import = new ImportService(db, storage, new MediaProbe(RealTools()), new FixedDiskSpace(500_000));
        await using var stream = File.OpenRead(Path.Combine(Fixtures, "fps-60.mp4"));

        // Act
        var result = await import.ImportAsync("owner-1", "Tight disk", true, "fps-60.mp4", stream);

        // Assert
        Assert.That(result.ProjectId, Is.Null);
        Expect.Some(result.Errors, e => e.Message.Contains("Storage is unavailable"));
    }

    [Test]
    [Category("RealMedia")]
    public async Task Startup_cleanup_keeps_preparing_project_original_and_deletion_removes_both_files()
    {
        var probe = new MediaProbe(RealTools());
        Guid projectId;
        string originalPath;
        using (var db = NewDb())
        {
            var import = new ImportService(db, storage, probe, new FixedDiskSpace(10_000_000_000));
            await using var stream = File.OpenRead(Path.Combine(Fixtures, "fps-60.mp4"));
            var result = await import.ImportAsync("owner-1", "Preparing clip", true, "fps-60.mp4", stream);
            projectId = result.ProjectId!.Value;
            originalPath = db.Sources.Single(s => s.ProjectId == projectId).OriginalPath!;
            Assert.That(db.Sources.Single(s => s.ProjectId == projectId).StoredPath, Is.Null);
        }

        // StartupCleanup must treat OriginalPath as owned even while StoredPath is null.
        using (var db = NewDb())
        {
            var active = new ActiveRuns();
            var host = new ToolHost(Environment.MachineName);
            var deletion = new ProjectDeletion(db, storage, active, host);
            var cleanup = new StartupCleanup(db, storage, deletion, active, host);
            var report = await cleanup.RunAsync();
            Assert.That(report.Removed, Is.EqualTo(0));
            Assert.That(File.Exists(originalPath), Is.True);
        }

        // Now normalize it so both OriginalPath and StoredPath exist, then delete the project.
        var services = new ServiceCollection().AddScoped(_ => NewDb()).BuildServiceProvider();
        using (var db = NewDb())
        {
            var jobId = db.Jobs.Single(j => j.ProjectId == projectId && j.Type == JobType.Normalize).Id;
            var handler = new NormalizeHandler(RealTools(), storage, probe, new FixedDiskSpace(10_000_000_000),
                services.GetRequiredService<IServiceScopeFactory>());
            var outcome = await handler.RunAsync(new JobRun(jobId, projectId, 1, new CappedLog(), (_, _) => Task.CompletedTask), CancellationToken.None);
            Assert.That(outcome.Succeeded, Is.True);
            await outcome.Publish!(db);
            await db.SaveChangesAsync();
        }

        string workingPath;
        using (var db = NewDb())
        {
            workingPath = db.Sources.Single(s => s.ProjectId == projectId).StoredPath!;
            Assert.That(File.Exists(workingPath), Is.True);
            Assert.That(File.Exists(originalPath), Is.True);

            var deletion = new ProjectDeletion(db, storage, new ActiveRuns(), new ToolHost(Environment.MachineName));
            var deleted = await deletion.DeleteAsync("owner-1", projectId);
            Assert.That(deleted.State, Is.EqualTo(ProjectLifecycle.Deleted));
        }

        Assert.That(File.Exists(originalPath), Is.False);
        Assert.That(File.Exists(workingPath), Is.False);
        Assert.That(Directory.Exists(Path.GetDirectoryName(originalPath)!), Is.False);
    }

    [Test]
    [Category("RealMedia")]
    public async Task Export_manifest_and_summary_record_working_copy_and_original_identity()
    {
        var (projectId, outcome) = await ImportAndNormalizeAsync("bt601-30fps.mp4");
        Assert.That(outcome.Succeeded, Is.True);

        Guid renderJobId;
        string originalSha;
        using (var db = NewDb())
        {
            originalSha = db.Sources.Single(s => s.ProjectId == projectId).OriginalSha256!;
            var plans = new PlanService(db);
            var current = (await plans.CurrentAsync("owner-1", projectId))!;
            var approved = await plans.ApproveAsync("owner-1", projectId, current.Revision, current.Digest, reviewed: true);
            Assert.That(approved.Error, Is.Null);
            var export = new ExportService(db, new JobQueue(db), plans);
            var submitted = await export.RequestAsync("owner-1", projectId, approved.ApprovalId!.Value);
            Assert.That(submitted.Error, Is.Null);
            renderJobId = submitted.Job!.Id;
        }

        var services = new ServiceCollection()
            .AddScoped(_ => NewDb())
            .AddScoped<PlanService>()
            .BuildServiceProvider();
        var renderer = new RenderHandler(RealTools(), storage, new MediaProbe(RealTools()),
            new FixedDiskSpace(10_000_000_000), services.GetRequiredService<IServiceScopeFactory>());
        var renderOutcome = await renderer.RunAsync(
            new JobRun(renderJobId, projectId, 1, new CappedLog(), (_, _) => Task.CompletedTask), CancellationToken.None);
        Assert.That(renderOutcome.Succeeded, Is.True, renderOutcome.Error);

        using (var db = NewDb())
        {
            await renderOutcome.Publish!(db);
            await db.SaveChangesAsync();
            var exp = db.Exports.Single(e => e.ProjectId == projectId);
            using var zip = ZipFile.OpenRead(Path.Combine(exp.Folder, ExportService.PackageName));
            using var manifestReader = new StreamReader(zip.GetEntry("manifest.json")!.Open());
            using var doc = JsonDocument.Parse(await manifestReader.ReadToEndAsync());
            var src = doc.RootElement.GetProperty("source");
            Assert.That(src.GetProperty("workingCopy").GetBoolean(), Is.True);
            Assert.That(src.GetProperty("originalSha256").GetString(), Is.EqualTo(originalSha));
            Assert.That(src.GetProperty("originalSummary").GetString(), Does.Contain("BT.601"));

            using var summaryReader = new StreamReader(zip.GetEntry("summary.txt")!.Open());
            var summary = await summaryReader.ReadToEndAsync();
            Assert.That(summary, Does.Contain("Rendered from a 30 fps working copy"));
            Assert.That(summary, Does.Contain(originalSha));
        }
    }

    [Test]
    [Category("RealMedia")]
    public async Task Bundled_sample_is_accepted_on_the_tested_list_for_normalization()
    {
        var samplePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "src", "RoughCut.Web", "wwwroot", "media", "sample", "sample.mp4"));
        var report = await new MediaProbe(RealTools()).ProbeAsync(samplePath);
        Assert.That(report, Is.Not.Null);
        var check = MediaFormat.CheckImport(report!);
        Assert.That(check.Decision, Is.EqualTo(ImportDecision.NeedsNormalize));
    }
}
