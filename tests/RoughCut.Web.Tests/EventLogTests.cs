using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoughCut.Web.Data;
using RoughCut.Web.Media;

namespace RoughCut.Web.Tests;

// PRD §6.5: local event records with durations and counts only, never transcript text, titles or media.
[Trait("Category", "RealMedia")]
public sealed class EventLogTests : IDisposable
{
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media");

    readonly SqliteConnection connection = new("Data Source=:memory:");
    readonly string app = Directory.CreateTempSubdirectory("roughcut-events-").FullName;
    readonly PrivateStorage storage;

    public EventLogTests()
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

    async Task<ImportResult> Import(string fixture, bool consent = true)
    {
        using var db = NewDb();
        await using var upload = File.OpenRead(Path.Combine(Fixtures, fixture));
        var probe = new MediaProbe(Options.Create(new LocalToolsOptions { FfprobePath = TestTools.Ffprobe() }));
        return await new ImportService(db, storage, probe).ImportAsync("owner-1", "Secret lesson title", consent, fixture, upload);
    }

    List<AppEvent> Events()
    {
        using var db = NewDb();
        return [.. db.Events.OrderBy(e => e.Id)];
    }

    [Fact]
    public async Task A_supported_import_records_import_validated_with_its_duration()
    {
        var result = await Import("valid.mp4");

        var recorded = Assert.Single(Events());
        Assert.Equal(EventKind.ImportValidated, recorded.Kind);
        Assert.Equal(result.ProjectId, recorded.ProjectId);
        Assert.Equal("owner-1", recorded.OwnerId);
        Assert.True(recorded.DurationMs >= 0);
    }

    [Fact]
    public async Task A_rejected_import_records_import_rejected()
    {
        var result = await Import("vfr.mp4");

        var recorded = Assert.Single(Events());
        Assert.Equal(EventKind.ImportRejected, recorded.Kind);
        Assert.Equal(result.ProjectId, recorded.ProjectId);
    }

    [Fact]
    public async Task A_refused_form_records_nothing()
    {
        await Import("valid.mp4", consent: false);

        Assert.Empty(Events());
    }

    [Fact]
    public void An_event_cannot_carry_text_beyond_the_owner_id()
    {
        // The record itself makes leaking a title, file name or transcript impossible.
        var textFields = typeof(AppEvent).GetProperties().Where(p => p.PropertyType == typeof(string)).Select(p => p.Name);

        Assert.Equal(["OwnerId"], textFields);
    }

    [Fact]
    public void Database_commands_are_not_written_to_the_console_log()
    {
        // The job worker polls every second; logging each query would bury real warnings.
        using var testApp = new TestApp();
        var configuration = (Microsoft.Extensions.Configuration.IConfiguration)testApp.Services
            .GetService(typeof(Microsoft.Extensions.Configuration.IConfiguration))!;

        Assert.Equal("Warning", configuration["Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command"]);
    }

    [Fact]
    public void The_event_kinds_are_exactly_the_PRD_taxonomy()
    {
        Assert.Equal(
            [
                "ImportValidated", "ImportRejected", "AnalysisCompleted", "AnalysisFailed",
                "SuggestionKept", "SuggestionRemoved", "PlanApproved", "PlanRevoked",
                "RenderCompleted", "RenderFailed", "RenderCancelled", "ExportDownloaded",
                "CleanupCompleted", "CleanupFailed",
            ],
            Enum.GetNames<EventKind>());
    }
}
