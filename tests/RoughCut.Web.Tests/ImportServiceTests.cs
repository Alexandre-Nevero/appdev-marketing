using System.Data.Common;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// F-001 import end to end: real files, real ffprobe, real SQLite (FRD §2 F-001, §7 TC-001).
[Trait("Category", "RealMedia")]
public sealed class ImportServiceTests : IDisposable
{
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    readonly SqliteConnection connection = new("Data Source=:memory:");
    readonly string app = Directory.CreateTempSubdirectory("roughcut-import-").FullName;
    readonly PrivateStorage storage;

    public ImportServiceTests()
    {
        connection.Open();
        storage = new PrivateStorage("App_Data", contentRoot: app, webRoot: Path.Combine(app, "wwwroot"));
        using var db = NewDb();
        db.Database.Migrate();
        db.Users.Add(new IdentityUser { Id = "owner-1", UserName = "owner", NormalizedUserName = "OWNER" });
        db.SaveChanges();
    }

    public void Dispose()
    {
        connection.Dispose();
        Directory.Delete(app, recursive: true);
    }

    RoughCutDb NewDb() => new(new DbContextOptionsBuilder<RoughCutDb>().UseSqlite(connection).Options);

    ImportService Service(RoughCutDb db, string? ffprobe = "found", long? maxBytes = null)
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
    [Fact]
    public async Task An_original_whose_project_could_not_be_saved_is_removed()
    {
        using var db = NewDb();
        await using var upload = File.OpenRead(Path.Combine(Fixtures, "valid.mp4"));

        // An account that does not exist: the database refuses the project.
        await Assert.ThrowsAsync<DbUpdateException>(() => Service(db).ImportAsync("no-such-owner", "Lesson", true, "valid.mp4", upload));

        Assert.Empty(FilesInStorage());
        Assert.Empty(Directory.Exists(Path.Combine(storage.Root, "sources")) ? Directory.GetDirectories(Path.Combine(storage.Root, "sources")) : []);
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
        using var db = new RoughCutDb(new DbContextOptionsBuilder<RoughCutDb>().UseSqlite(connection).AddInterceptors(interceptor).Options);
        await using var upload = File.OpenRead(Path.Combine(Fixtures, "valid.mp4"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).ImportAsync("owner-1", "Lesson", true, "valid.mp4", upload));
        return FilesInStorage();
    }

    [Fact]
    public async Task A_commit_that_failed_after_it_took_effect_keeps_the_saved_projects_original()
    {
        var files = await ImportThroughFailingCommitAsync(new FailingCommit(afterCommit: true));

        using var db = NewDb();
        var source = db.Sources.Single();
        Assert.Equal(SourceState.Ready, db.Projects.Single().State);
        Assert.Equal(source.StoredPath, Assert.Single(files));
        Assert.Equal(File.ReadAllBytes(Path.Combine(Fixtures, "valid.mp4")), File.ReadAllBytes(source.StoredPath!));
    }

    [Fact]
    public async Task A_commit_that_never_took_effect_removes_the_unowned_original()
    {
        var files = await ImportThroughFailingCommitAsync(new FailingCommit(afterCommit: false));

        Assert.Equal(0, Projects());
        Assert.Empty(files);
    }

    [Fact]
    public async Task When_the_commit_outcome_cannot_be_told_the_original_is_kept_for_later_cleanup()
    {
        var files = await ImportThroughFailingCommitAsync(new FailingCommit(afterCommit: true, resolutionFails: true));

        Assert.Single(files);   // never deleted on a guess; start-up cleanup removes it if no project owns it
    }

    int Projects()
    {
        using var db = NewDb();
        return db.Projects.Count();
    }

    [Fact]
    public async Task A_valid_recording_becomes_a_ready_project_with_its_original_kept_privately()
    {
        var result = await Import("valid.mp4", title: "  Lesson 4 - Recursion  ");

        Assert.Empty(result.Errors);
        var (project, source) = Saved(result.ProjectId!.Value);
        Assert.Equal(SourceState.Ready, project.State);
        Assert.Equal("Lesson 4 - Recursion", project.Title);
        Assert.Equal("owner-1", project.OwnerId);

        var original = File.ReadAllBytes(Path.Combine(Fixtures, "valid.mp4"));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(original)), source.Sha256);
        Assert.Equal(original.LongLength, source.Bytes);
        Assert.NotNull(source.StoredPath);
        Assert.StartsWith(storage.Root, source.StoredPath);
        Assert.Equal(original, File.ReadAllBytes(source.StoredPath));   // byte-for-byte unchanged
        Assert.Equal(("H.264", "AAC", 320, 180, 30, 2_000L),
            (source.VideoCodec, source.AudioCodec, source.Width, source.Height, source.FramesPerSecond, source.DurationMs));
        Assert.Null(source.Rejection);
    }

    [Fact]
    public async Task Nothing_is_left_in_staging_after_a_successful_import()
    {
        var result = await Import("valid.mp4");

        Assert.Equal(Saved(result.ProjectId!.Value).Source.StoredPath, Assert.Single(FilesInStorage()));
    }

    [Fact]
    public async Task Consent_is_recorded_with_its_time()
    {
        var before = DateTime.UtcNow;
        var result = await Import("valid.mp4");

        var project = Saved(result.ProjectId!.Value).Project;
        Assert.InRange(project.ConsentedAtUtc, before, DateTime.UtcNow);
    }

    [Theory]
    [InlineData("video-mpeg4.mp4", "mpeg4")]
    [InlineData("vfr.mp4", "Variable frame rate")]
    [InlineData("rotated-90.mp4", "rotated")]
    [InlineData("over-10-minutes.mp4", "10 minutes")]
    public async Task An_unsupported_recording_is_rejected_with_its_reason_and_no_media_is_kept(string fixture, string reason)
    {
        var result = await Import(fixture);

        var (project, source) = Saved(result.ProjectId!.Value);
        Assert.Equal(SourceState.Rejected, project.State);
        Assert.Contains(reason, source.Rejection);
        Assert.Null(source.StoredPath);
        Assert.Empty(FilesInStorage());
    }

    [Theory]
    [InlineData("not-media.mp4")]
    [InlineData("truncated.mp4")]
    public async Task A_file_that_is_not_readable_video_is_rejected(string fixture)
    {
        var result = await Import(fixture);

        var (project, source) = Saved(result.ProjectId!.Value);
        Assert.Equal(SourceState.Rejected, project.State);
        Assert.Contains("could not be read", source.Rejection);
        Assert.Empty(FilesInStorage());
    }

    [Fact]
    public async Task A_subtitle_stream_is_accepted_and_disclosed()
    {
        var result = await Import("with-subtitles.mp4");

        var (project, source) = Saved(result.ProjectId!.Value);
        Assert.Equal(SourceState.Ready, project.State);
        Assert.Contains("subtitle", Assert.Single(source.Notes));
    }

    [Theory]
    [InlineData("", true, "Title")]
    [InlineData("   ", true, "Title")]
    [InlineData("Lesson 1", false, "Consent")]
    public async Task Missing_title_or_consent_is_refused_before_anything_is_written(string title, bool consent, string field)
    {
        using var db = NewDb();
        await using var upload = new MemoryStream(File.ReadAllBytes(Path.Combine(Fixtures, "valid.mp4")));

        var result = await Service(db).ImportAsync("owner-1", title, consent, "valid.mp4", upload);

        Assert.Null(result.ProjectId);
        Assert.Contains(result.Errors, e => e.Field == field);
        Assert.Equal(0, upload.Position);   // the upload was not even read
        Assert.Empty(FilesInStorage());
        Assert.Equal(0, Projects());
    }

    [Theory]
    [InlineData(@"C:\Users\someone\Desktop\lesson.mp4", "lesson.mp4")]
    [InlineData("../../secret/lesson.mp4", "lesson.mp4")]
    [InlineData("lesson.mp4", "lesson.mp4")]
    public async Task Only_the_file_name_is_kept_never_a_path(string uploadedName, string expected)
    {
        var result = await Import("valid.mp4", fileName: uploadedName);

        Assert.Equal(expected, Saved(result.ProjectId!.Value).Source.DisplayName);
    }

    [Fact]
    public void The_size_cap_is_1_GiB()
    {
        using var db = NewDb();

        Assert.Equal(1_073_741_824, Service(db).MaxBytes);
    }

    [Fact]
    public async Task A_file_exactly_at_the_size_cap_is_accepted()
    {
        var result = await Import("valid.mp4", maxBytes: 80_962);   // valid.mp4 is 80 962 bytes

        Assert.Equal(SourceState.Ready, Saved(result.ProjectId!.Value).Project.State);
    }

    [Fact]
    public async Task A_file_over_the_size_cap_is_refused_without_reading_all_of_it()
    {
        using var db = NewDb();
        await using var upload = new EndlessZeros();

        var result = await Service(db, maxBytes: 1_000).ImportAsync("owner-1", "Big", true, "big.mp4", upload);

        Assert.Null(result.ProjectId);
        Assert.Contains(result.Errors, e => e.Field == "Recording" && e.Message.Contains("larger than 1 GiB"));
        Assert.True(upload.BytesRead < 1_000_000, $"read {upload.BytesRead} bytes of an endless upload");
        Assert.Empty(FilesInStorage());
        Assert.Equal(0, Projects());
    }

    [Fact]
    public async Task A_missing_ffprobe_is_reported_and_the_upload_is_cleaned_up()
    {
        var result = await Import("valid.mp4", ffprobe: null);

        Assert.Null(result.ProjectId);
        Assert.Contains(result.Errors, e => e.Field == "" && e.Message.Contains("local processing dependency is unavailable"));
        Assert.Empty(FilesInStorage());
        Assert.Equal(0, Projects());
    }

    [Fact]
    public async Task Unavailable_storage_is_reported_and_nothing_is_saved()
    {
        Directory.CreateDirectory(storage.Root);
        File.WriteAllText(storage.Staging, "a file where the staging folder should be");

        var result = await Import("valid.mp4");

        Assert.Null(result.ProjectId);
        Assert.Contains(result.Errors, e => e.Field == "" && e.Message.Contains("Storage is unavailable"));
        Assert.Equal(0, Projects());
    }

    [Fact]
    public void The_app_provides_the_import_service()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Test"));
        using var scope = factory.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ImportService>());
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
