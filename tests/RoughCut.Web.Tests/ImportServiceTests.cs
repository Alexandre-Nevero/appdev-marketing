using System.Data.Common;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// F-001 import end to end: real files, real ffprobe, real SQL Server (FRD §2 F-001, §7 TC-001).
[Category("RealMedia")]
public sealed class ImportServiceTests : IDisposable
{
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    readonly TestDb database = new();
    readonly string app = Directory.CreateTempSubdirectory("roughcut-import-").FullName;
    readonly PrivateStorage storage;

    public ImportServiceTests()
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

    ImportService Service(ApplicationDbContext db, string? ffprobe = "found", long? maxBytes = null)
    {
        var tools = new LocalToolsOptions { FfprobePath = ffprobe == "found" ? TestTools.Ffprobe() : ffprobe };
        var service = new ImportService(db, storage, new MediaProbe(Options.Create(tools)));
        return maxBytes is { } max ? service.WithMaxBytes(max) : service;
    }

    async Task<ImportResult> Import(string fixture, string title = "Lesson 1", bool consent = true,
        string? fileName = null, string? ffprobe = "found", long? maxBytes = null)
    {
        using var db = NewDb();
        await using var upload = File.OpenRead(Path.Combine(Fixtures, fixture));
        return await Service(db, ffprobe, maxBytes)
            .ImportAsync("owner-1", title, consent, fileName ?? fixture, upload);
    }

    (Project Project, Source Source) Saved(Guid id)
    {
        using var db = NewDb();
        var project = db.Projects.Single(p => p.Id == id);
        return (project, db.Sources.Single(s => s.ProjectId == id));
    }

    string[] FilesInStorage() =>
        Directory.Exists(storage.Root) ? Directory.GetFiles(storage.Root, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".db")).ToArray() : [];

    // Audit 2026-12 (issue 1): the original is moved into sources/ before the project is saved. When that save fails,
    // the moved original must go too; nothing else would ever own it.
    [Test]
    public async Task An_original_whose_project_could_not_be_saved_is_removed()
    {
        using var db = NewDb();
        await using var upload = File.OpenRead(Path.Combine(Fixtures, "valid.mp4"));

        // An account that does not exist: the database refuses the project.
        Assert.ThrowsAsync<DbUpdateException>(() => Service(db).ImportAsync("no-such-owner", "Lesson", true, "valid.mp4", upload));

        Assert.That(FilesInStorage(), Is.Empty);
        Assert.That(Directory.Exists(Path.Combine(storage.Root, "sources")) ? Directory.GetDirectories(Path.Combine(storage.Root, "sources")) : [], Is.Empty);
    }

    // 2026-12 final review, finding 3: a commit can fail after it took effect (an error reported once it committed).
    // The original is then owned by a saved project and must stay. Only an original whose project is known not to be
    // saved is removed; when that cannot be told, it is kept for start-up cleanup (which removes unowned originals).
    sealed class FailingCommit(bool afterCommit, bool resolutionFails = false) : DbCommandInterceptor, IDbTransactionInterceptor
    {
        bool failed;

        public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (!afterCommit) return Task.CompletedTask;
            failed = true;
            throw new InvalidOperationException("The connection dropped as the commit was acknowledged.");
        }

        public ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData,
            InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (afterCommit) return ValueTask.FromResult(result);
            failed = true;
            throw new InvalidOperationException("The connection dropped before the commit.");
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            failed && resolutionFails ? throw new InvalidOperationException("The database is unreachable.") : ValueTask.FromResult(result);
    }

    async Task<string[]> ImportThroughFailingCommitAsync(FailingCommit interceptor)
    {
        using var db = database.NewDb(interceptor);
        await using var upload = File.OpenRead(Path.Combine(Fixtures, "valid.mp4"));
        Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).ImportAsync("owner-1", "Lesson", true, "valid.mp4", upload));
        return FilesInStorage();
    }

    [Test]
    public async Task A_commit_that_failed_after_it_took_effect_keeps_the_saved_projects_original()
    {
        var files = await ImportThroughFailingCommitAsync(new FailingCommit(afterCommit: true));

        using var db = NewDb();
        var source = db.Sources.Single();
        Assert.That(db.Projects.Single().State, Is.EqualTo(SourceState.Ready));
        Assert.That(Expect.Single(files), Is.EqualTo(source.StoredPath));
        Assert.That(File.ReadAllBytes(source.StoredPath!), Is.EqualTo(File.ReadAllBytes(Path.Combine(Fixtures, "valid.mp4"))));
    }

    [Test]
    public async Task A_commit_that_never_took_effect_removes_the_unowned_original()
    {
        // Act
        var files = await ImportThroughFailingCommitAsync(new FailingCommit(afterCommit: false));

        // Assert
        Assert.That(Projects(), Is.EqualTo(0));
        Assert.That(files, Is.Empty);
    }

    [Test]
    public async Task When_the_commit_outcome_cannot_be_told_the_original_is_kept_for_later_cleanup()
    {
        // Act
        var files = await ImportThroughFailingCommitAsync(new FailingCommit(afterCommit: true, resolutionFails: true));

        // Assert
        Assert.That(files, Has.Exactly(1).Items);   // never deleted on a guess; start-up cleanup removes it if no project owns it
    }

    int Projects()
    {
        using var db = NewDb();
        return db.Projects.Count();
    }

    [Test]
    public async Task A_duplicate_is_a_new_project_with_its_own_copy_of_the_original()
    {
        // Arrange
        var first = (await Import("valid.mp4", title: "Lesson 4")).ProjectId!.Value;

        // Act
        ImportResult copy;
        using (var db = NewDb())
            copy = await Service(db).DuplicateAsync("owner-1", first, "Lesson 4 (copy)");

        // Assert
        Assert.That(copy.Errors, Is.Empty);
        var (project, source) = Saved(copy.ProjectId!.Value);
        var (_, original) = Saved(first);
        Assert.That(project.Title, Is.EqualTo("Lesson 4 (copy)"));
        Assert.That(project.State, Is.EqualTo(SourceState.Ready));
        Assert.That(source.OriginalPath, Is.Not.EqualTo(original.OriginalPath));   // deleting one never removes the other's file
        Assert.That(source.OriginalSha256, Is.EqualTo(original.OriginalSha256));
        Assert.That(File.Exists(original.OriginalPath) && File.Exists(source.OriginalPath), Is.True);
    }

    [Test]
    public async Task Someone_elses_project_cannot_be_duplicated()
    {
        // Arrange
        var first = (await Import("valid.mp4", title: "Lesson 4")).ProjectId!.Value;

        // Act
        using var db = NewDb();
        var copy = await Service(db).DuplicateAsync("owner-2", first, "Mine now");

        // Assert
        Assert.That(copy.ProjectId, Is.Null);
        Assert.That(Projects(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_valid_recording_becomes_a_ready_project_with_its_original_kept_privately()
    {
        var result = await Import("valid.mp4", title: "  Lesson 4 - Recursion  ");

        Assert.That(result.Errors, Is.Empty);
        var (project, source) = Saved(result.ProjectId!.Value);
        Assert.That(project.State, Is.EqualTo(SourceState.Ready));
        Assert.That(project.Title, Is.EqualTo("Lesson 4 - Recursion"));
        Assert.That(project.OwnerId, Is.EqualTo("owner-1"));

        var original = File.ReadAllBytes(Path.Combine(Fixtures, "valid.mp4"));
        Assert.That(source.Sha256, Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData(original))));
        Assert.That(source.Bytes, Is.EqualTo(original.LongLength));
        Assert.That(source.StoredPath, Is.Not.Null);
        Assert.That(source.StoredPath, Does.StartWith(storage.Root));
        Assert.That(File.ReadAllBytes(source.StoredPath), Is.EqualTo(original));   // byte-for-byte unchanged
        Assert.That((source.VideoCodec, source.AudioCodec, source.Width, source.Height, source.FramesPerSecond, source.DurationMs), Is.EqualTo(("H.264", "AAC", 320, 180, 30, 2_000L)));
        Assert.That(source.Rejection, Is.Null);
    }

    [Test]
    public async Task Nothing_is_left_in_staging_after_a_successful_import()
    {
        // Act
        var result = await Import("valid.mp4");

        // Assert
        Assert.That(Expect.Single(FilesInStorage()), Is.EqualTo(Saved(result.ProjectId!.Value).Source.StoredPath));
    }

    [Test]
    public async Task Consent_is_recorded_with_its_time()
    {
        var before = DateTime.UtcNow;
        var result = await Import("valid.mp4");

        var project = Saved(result.ProjectId!.Value).Project;
        Assert.That(project.ConsentedAtUtc, Is.InRange(before, DateTime.UtcNow));
    }

    [TestCase("video-mpeg4.mp4", "mpeg4")]
    [TestCase("audio-mp3.mp4", "mp3")]
    [TestCase("no-audio.mp4", "no audio stream")]
    [TestCase("hdr-hlg.mp4", "Turn off HDR video")]
    [TestCase("over-10-minutes.mp4", "10 minutes")]
    public async Task An_unsupported_recording_is_rejected_with_its_reason_and_no_media_is_kept(string fixture, string reason)
    {
        var result = await Import(fixture);

        var (project, source) = Saved(result.ProjectId!.Value);
        Assert.That(project.State, Is.EqualTo(SourceState.Rejected));
        Assert.That(source.Rejection, Does.Contain(reason));
        Assert.That(source.StoredPath, Is.Null);
        Assert.That(FilesInStorage(), Is.Empty);
    }

    [TestCase("not-media.mp4")]
    [TestCase("truncated.mp4")]
    public async Task A_file_that_is_not_readable_video_is_rejected(string fixture)
    {
        var result = await Import(fixture);

        var (project, source) = Saved(result.ProjectId!.Value);
        Assert.That(project.State, Is.EqualTo(SourceState.Rejected));
        Assert.That(source.Rejection, Does.Contain("could not be read"));
        Assert.That(FilesInStorage(), Is.Empty);
    }

    [Test]
    public async Task A_subtitle_stream_is_accepted_and_disclosed()
    {
        var result = await Import("with-subtitles.mp4");

        var (project, source) = Saved(result.ProjectId!.Value);
        Assert.That(project.State, Is.EqualTo(SourceState.Ready));
        Assert.That(Expect.Single(source.Notes), Does.Contain("subtitle"));
    }

    [TestCase("", true, "Title")]
    [TestCase("   ", true, "Title")]
    [TestCase("Lesson 1", false, "Consent")]
    public async Task Missing_title_or_consent_is_refused_before_anything_is_written(string title, bool consent, string field)
    {
        // Arrange
        using var db = NewDb();
        await using var upload = new MemoryStream(File.ReadAllBytes(Path.Combine(Fixtures, "valid.mp4")));

        // Act
        var result = await Service(db).ImportAsync("owner-1", title, consent, "valid.mp4", upload);

        // Assert
        Assert.That(result.ProjectId, Is.Null);
        Expect.Some(result.Errors, e => e.Field == field);
        Assert.That(upload.Position, Is.EqualTo(0));   // the upload was not even read
        Assert.That(FilesInStorage(), Is.Empty);
        Assert.That(Projects(), Is.EqualTo(0));
    }

    [TestCase(@"C:\Users\someone\Desktop\lesson.mp4", "lesson.mp4")]
    [TestCase("../../secret/lesson.mp4", "lesson.mp4")]
    [TestCase("lesson.mp4", "lesson.mp4")]
    public async Task Only_the_file_name_is_kept_never_a_path(string uploadedName, string expected)
    {
        // Act
        var result = await Import("valid.mp4", fileName: uploadedName);

        // Assert
        Assert.That(Saved(result.ProjectId!.Value).Source.DisplayName, Is.EqualTo(expected));
    }

    [Test]
    public void The_size_cap_is_1_GiB()
    {
        // Act
        using var db = NewDb();

        // Assert
        Assert.That(Service(db).MaxBytes, Is.EqualTo(1_073_741_824));
    }

    [Test]
    public async Task A_file_exactly_at_the_size_cap_is_accepted()
    {
        // Act
        var result = await Import("valid.mp4", maxBytes: 80_962);   // valid.mp4 is 80 962 bytes

        // Assert
        Assert.That(Saved(result.ProjectId!.Value).Project.State, Is.EqualTo(SourceState.Ready));
    }

    [Test]
    public async Task A_file_over_the_size_cap_is_refused_without_reading_all_of_it()
    {
        // Arrange
        using var db = NewDb();
        await using var upload = new EndlessZeros();

        // Act
        var result = await Service(db, maxBytes: 1_000).ImportAsync("owner-1", "Big", true, "big.mp4", upload);

        // Assert
        Assert.That(result.ProjectId, Is.Null);
        Expect.Some(result.Errors, e => e.Field == "Recording" && e.Message.Contains("larger than 1 GiB"));
        Assert.That(upload.BytesRead < 1_000_000, Is.True, $"read {upload.BytesRead} bytes of an endless upload");
        Assert.That(FilesInStorage(), Is.Empty);
        Assert.That(Projects(), Is.EqualTo(0));
    }

    [Test]
    public async Task A_missing_ffprobe_is_reported_and_the_upload_is_cleaned_up()
    {
        // Act
        var result = await Import("valid.mp4", ffprobe: null);

        // Assert
        Assert.That(result.ProjectId, Is.Null);
        Expect.Some(result.Errors, e => e.Field == "" && e.Message.Contains("local processing dependency is unavailable"));
        Assert.That(FilesInStorage(), Is.Empty);
        Assert.That(Projects(), Is.EqualTo(0));
    }

    [Test]
    public async Task Unavailable_storage_is_reported_and_nothing_is_saved()
    {
        // Arrange
        Directory.CreateDirectory(storage.Root);
        File.WriteAllText(storage.Staging, "a file where the staging folder should be");

        // Act
        var result = await Import("valid.mp4");

        // Assert
        Assert.That(result.ProjectId, Is.Null);
        Expect.Some(result.Errors, e => e.Field == "" && e.Message.Contains("Storage is unavailable"));
        Assert.That(Projects(), Is.EqualTo(0));
    }

    [Test]
    public void The_app_provides_the_import_service()
    {
        using var factory = new TestApp();
        using var scope = factory.Services.CreateScope();

        Assert.That(scope.ServiceProvider.GetRequiredService<ImportService>(), Is.Not.Null);
    }

    // An upload that never ends: proves the size cap stops reading early instead of buffering everything.
    sealed class EndlessZeros : Stream
    {
        public long BytesRead { get; private set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Clear(buffer, offset, count);
            BytesRead += count;
            return count;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
