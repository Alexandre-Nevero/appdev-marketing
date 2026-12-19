using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Media;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// ERR-003 before writing: import and render refuse when free space would fall below the reserve (F-001, F-006).
// The disk is a stand-in whose free space each test sets; the media and tools are real.
[Category("RealMedia")]
public sealed class DiskSpaceTests
{
    const string StorageUnavailable = "Storage is unavailable. Your original has not been replaced.";
    const long Reserve = 1_000_000;
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    sealed class TestDisk() : DiskSpace(Reserve)
    {
        public long Free { get; set; } = long.MaxValue / 2;
        public override long FreeBytes(string path) => Free;
    }

    readonly TestDisk disk = new();
    TestApp app = null!;
    string owner = "";
    string root = "";

    [SetUp]
    public async Task InitializeAsync()
    {
        app = new TestApp(services =>
        {
            services.Configure<LocalToolsOptions>(tools =>
            {
                tools.FfprobePath = TestTools.Ffprobe();
                tools.FfmpegPath = TestTools.Ffmpeg();
            });
            services.AddSingleton<DiskSpace>(disk);
        });
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        app.WithDb(db => owner = db.Users.Single().Id);
        root = app.Services.GetRequiredService<PrivateStorage>().Root;
    }

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    async Task<ImportResult> ImportAsync(string fixture)
    {
        using var scope = app.Services.CreateScope();
        await using var upload = File.OpenRead(Path.Combine(Fixtures, fixture));
        return await scope.ServiceProvider.GetRequiredService<ImportService>()
            .ImportAsync(owner, "Lesson", true, fixture, upload);
    }

    [Test]
    public async Task An_import_that_would_eat_into_the_reserve_is_refused_before_anything_is_written()
    {
        // Arrange
        var size = new FileInfo(Path.Combine(Fixtures, "valid.mp4")).Length;
        disk.Free = Reserve + size - 1;   // one byte short

        // Act
        var result = await ImportAsync("valid.mp4");

        // Assert
        Assert.That(result.ProjectId, Is.Null);
        Assert.That(Expect.Single(result.Errors).Message, Is.EqualTo(StorageUnavailable));
        app.WithDb(db => Assert.That(db.Projects, Is.Empty));
        var staging = Path.Combine(root, "staging");
        Assert.That(Directory.Exists(staging) ? Directory.GetFiles(staging) : [], Is.Empty);
    }

    [Test]
    public async Task An_import_that_fits_above_the_reserve_goes_ahead()
    {
        // Arrange
        var size = new FileInfo(Path.Combine(Fixtures, "valid.mp4")).Length;
        disk.Free = Reserve + size;

        // Act
        var result = await ImportAsync("valid.mp4");

        // Assert
        Assert.That(result.ProjectId, Is.Not.Null);
    }

    [Test]
    public async Task A_render_without_room_for_its_output_fails_with_the_storage_message()
    {
        // Arrange
        var project = (await ImportAsync("render-6s.mp4")).ProjectId!.Value;
        long sourceBytes = 0;
        app.WithDb(db => sourceBytes = db.Sources.Single().Bytes);
        Guid jobId;
        using (var scope = app.Services.CreateScope())
        {
            var plans = scope.ServiceProvider.GetRequiredService<PlanService>();
            var plan = (await plans.CurrentAsync(owner, project))!;
            var approval = (await plans.ApproveAsync(owner, project, plan.Revision, plan.Digest, true)).ApprovalId!.Value;
            disk.Free = Reserve + 2 * sourceBytes - 1;   // the render needs room for the video and its package
            jobId = (await scope.ServiceProvider.GetRequiredService<ExportService>().RequestAsync(owner, project, approval)).Job!.Id;
        }

        // Act
        JobRecord job = null!;
        for (var i = 0; i < 600; i++)
        {
            app.WithDb(db => job = db.Jobs.AsNoTracking().Single(j => j.Id == jobId));
            if (job.State is not (JobState.Queued or JobState.Running)) break;
            await Task.Delay(100);
        }

        // Assert
        Assert.That(job.State, Is.EqualTo(JobState.Failed));
        Assert.That(job.Error, Is.EqualTo(StorageUnavailable));
        app.WithDb(db => Assert.That(db.Exports, Is.Empty));
    }

    [Test]
    public void The_real_disk_reports_free_space_for_the_storage_folder()
    {
        // Act
        var real = new DiskSpace(Reserve);

        // Assert
        Assert.That(real.FreeBytes(root) > 0, Is.True);
        Assert.That(real.HasRoomFor(root, 0) == real.FreeBytes(root) >= Reserve, Is.True);
    }
}
