using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// F-007 and F-008 after a crash: on start, before any job runs, unfinished deletions are retried and
// private folders that no record owns any more are removed. Folders still in use are kept.
public sealed class StartupCleanupTests
{
    TestApp app = null!;
    string owner = "";
    string root = "";

    [SetUp]
    public async Task InitializeAsync()
    {
        // No background worker: each test runs the clean-up itself, except the one that checks the worker.
        app = new TestApp(services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        app.WithDb(db => owner = db.Users.Single().Id);
        root = app.Root;
    }

    [TearDown]
    public Task DisposeAsync()
    {
        app.Dispose();
        return Task.CompletedTask;
    }

    string Folder(params string[] parts)
    {
        var path = Path.Combine([root, .. parts]);
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "file.bin"), "private");
        return path;
    }

    string StagingFile(TimeSpan age)
    {
        var path = Path.Combine(Folder("staging"), Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "upload");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow - age);
        return path;
    }

    async Task<CleanupReport> RunAsync()
    {
        using var scope = app.Services.CreateScope();   // awaited inside, so the scope outlives the clean-up
        return await scope.ServiceProvider.GetRequiredService<StartupCleanup>().RunAsync();
    }

    Guid Project(ProjectLifecycle lifecycle, string? stored = null)
    {
        var id = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.Projects.Add(new Project { Id = id, OwnerId = owner, Title = "Lesson", State = SourceState.Ready, Lifecycle = lifecycle });
            db.Sources.Add(new Source { ProjectId = id, DisplayName = "a.mp4", Sha256 = new string('a', 64), StoredPath = stored });
            db.SaveChanges();
        });
        return id;
    }

    [Test]
    public async Task Work_and_staging_folders_left_by_a_crash_are_removed()
    {
        // Arrange
        var work = Folder("jobs", Guid.NewGuid().ToString("N"));
        var staged = Folder("exports", ".staging", Guid.NewGuid().ToString("N"));

        // Act
        var report = await RunAsync();

        // Assert
        Assert.That(Directory.Exists(work), Is.False);
        Assert.That(Directory.Exists(staged), Is.False);
        Assert.That(report.Removed, Is.EqualTo(2));
    }

    [Test]
    public async Task An_export_folder_without_a_record_is_removed_and_a_published_one_is_kept()
    {
        // Arrange
        var project = Project(ProjectLifecycle.Active);
        var orphan = Folder("exports", Guid.NewGuid().ToString("N"));
        var published = Folder("exports", Guid.NewGuid().ToString("N"));
        app.WithDb(db =>
        {
            var approval = new Approval { ProjectId = project, Digest = "d", Snapshot = "{}", ApproverId = owner };
            db.Approvals.Add(approval);
            db.Exports.Add(new ExportRecord { ProjectId = project, JobId = Guid.NewGuid(), ApprovalId = approval.Id, Digest = "d", Folder = published });
            db.SaveChanges();
        });

        // Act
        await RunAsync();

        // Assert
        Assert.That(Directory.Exists(orphan), Is.False);
        Assert.That(Directory.Exists(published), Is.True);
    }

    [Test]
    public async Task An_original_without_a_project_is_removed_and_a_kept_original_stays()
    {
        // Arrange
        var kept = Folder("sources", Guid.NewGuid().ToString("N"));
        Project(ProjectLifecycle.Active, Path.Combine(kept, "original.mp4"));
        var orphan = Folder("sources", Guid.NewGuid().ToString("N"));   // moved into place, then the save never happened

        // Act
        await RunAsync();

        // Assert
        Assert.That(Directory.Exists(orphan), Is.False);
        Assert.That(Directory.Exists(kept), Is.True);
    }

    [Test]
    public async Task Old_upload_staging_files_go_and_recent_ones_stay_for_an_import_in_progress()
    {
        // Arrange
        var old = StagingFile(TimeSpan.FromHours(2));
        var recent = StagingFile(TimeSpan.FromMinutes(1));

        // Act
        await RunAsync();

        // Assert
        Assert.That(File.Exists(old), Is.False);
        Assert.That(File.Exists(recent), Is.True);
    }

    [Test]
    public async Task An_unfinished_deletion_is_retried_and_completed()
    {
        // Arrange
        var folder = Folder("sources", Guid.NewGuid().ToString("N"));
        var project = Project(ProjectLifecycle.CleanupFailed, Path.Combine(folder, "original.mp4"));
        File.WriteAllText(Path.Combine(folder, "original.mp4"), "bytes");

        // Act
        var report = await RunAsync();

        // Assert
        Assert.That(report.DeletionsFinished, Is.EqualTo(1));
        Assert.That(Directory.Exists(folder), Is.False);
        app.WithDb(db => Assert.That(db.Projects.AsNoTracking().Any(p => p.Id == project), Is.False));
    }

    [Test]
    public async Task Files_outside_the_managed_folders_are_never_touched()
    {
        // Arrange
        var mine = Path.Combine(root, "notes.txt");
        File.WriteAllText(mine, "not managed");
        var odd = Folder("jobs", "not-a-job-id");

        // Act
        await RunAsync();

        // Assert
        Assert.That(File.Exists(mine), Is.True);
        Assert.That(Directory.Exists(odd), Is.True);
    }

    [Test]
    public async Task The_worker_cleans_up_once_when_the_app_starts()
    {
        // Arrange
        app.Dispose();
        app = new TestApp();
        var work = Path.Combine(app.Root, "jobs", Guid.NewGuid().ToString("N"));   // before the app starts
        Directory.CreateDirectory(work);

        // Act
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");   // starts the app and its worker
        for (var i = 0; i < 100 && Directory.Exists(work); i++) await Task.Delay(100);

        // Assert
        Assert.That(Directory.Exists(work), Is.False);
    }
}
