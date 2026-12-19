using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// F-001 Projects list: the owner's projects as the rows Bennett's Projects page shows (ProjectSummary).
public sealed class ProjectListTests : IDisposable
{
    readonly TestDb database = new();

    public ProjectListTests()
    {
        using var db = NewDb();
        db.Database.Migrate();
        db.Users.AddRange(
            new IdentityUser { Id = "owner-1", UserName = "one", NormalizedUserName = "ONE" },
            new IdentityUser { Id = "owner-2", UserName = "two", NormalizedUserName = "TWO" });
        db.SaveChanges();
    }

    public void Dispose() => database.Dispose();

    ApplicationDbContext NewDb() => database.NewDb();

    Guid Add(string owner, string title, SourceState state, DateTime createdUtc, Action<Source>? source = null)
    {
        using var db = NewDb();
        var project = new Project { OwnerId = owner, Title = title, State = state, CreatedAtUtc = createdUtc };
        var row = new Source { ProjectId = project.Id, DisplayName = "lesson.mp4", Sha256 = "ab12" };
        source?.Invoke(row);
        db.Projects.Add(project);
        db.Sources.Add(row);
        db.SaveChanges();
        return project.Id;
    }

    Guid AddCandidate(Guid projectId, bool superseded = false)
    {
        using var db = NewDb();
        var run = new AnalysisRun { ProjectId = projectId, Number = db.AnalysisRuns.Count(r => r.ProjectId == projectId) + 1 };
        var candidate = new Candidate { RunId = run.Id, ProjectId = projectId, Kind = CandidateKind.Quiet, Superseded = superseded };
        db.AnalysisRuns.Add(run);
        db.Candidates.Add(candidate);
        db.SaveChanges();
        return candidate.Id;
    }

    void AddPlan(Guid projectId, int number, params Guid[] decided)
    {
        using var db = NewDb();
        var revision = new PlanRevision { ProjectId = projectId, Number = number, BasedOn = Math.Max(0, number - 1) };
        revision.Decisions.AddRange(decided.Select(candidateId => new PlanDecision
        {
            RevisionId = revision.Id,
            CandidateId = candidateId,
            Choice = DecisionChoice.Keep,
        }));
        db.PlanRevisions.Add(revision);
        db.SaveChanges();
    }

    async Task<IReadOnlyList<ProjectSummary>> List(string owner)
    {
        using var db = NewDb();
        return await new ProjectList(db).ForOwnerAsync(owner);
    }

    static DateTime Utc(int day, int hour) => new(2026, 11, day, hour, 0, 0, DateTimeKind.Utc);

    [Test]
    public async Task An_owner_without_projects_gets_an_empty_list()
    {
        Assert.That(await List("owner-1"), Is.Empty);
    }

    [Test]
    public async Task Only_the_owners_own_projects_are_listed()
    {
        // Arrange
        Add("owner-1", "Mine", SourceState.Ready, Utc(20, 9));
        Add("owner-2", "Someone else's", SourceState.Ready, Utc(21, 9));

        // Act
        var rows = await List("owner-1");

        // Assert
        Assert.That(Expect.Single(rows).Title, Is.EqualTo("Mine"));
    }

    [Test]
    public async Task Newest_projects_come_first()
    {
        // Arrange
        Add("owner-1", "Oldest", SourceState.Ready, Utc(18, 11));
        Add("owner-1", "Newest", SourceState.Ready, Utc(22, 10));
        Add("owner-1", "Middle", SourceState.Rejected, Utc(20, 17));

        // Act
        var rows = await List("owner-1");

        // Assert
        Assert.That(rows.Select(r => r.Title), Is.EqualTo(["Newest", "Middle", "Oldest"]));
    }

    [Test]
    public async Task A_ready_project_shows_its_media_facts_and_import_time()
    {
        // Arrange
        Add("owner-1", "Lesson 4", SourceState.Ready, Utc(21, 14), s =>
        {
            (s.DurationMs, s.VideoCodec, s.AudioCodec) = (402_000, "H.264", "AAC");
            (s.Width, s.Height, s.FramesPerSecond) = (1920, 1080, 30);
        });

        // Act
        var row = Expect.Single(await List("owner-1"));

        // Assert
        Assert.That(row.State, Is.EqualTo(SourceState.Ready));
        Assert.That(row.ImportedAt, Is.EqualTo(new DateTimeOffset(2026, 11, 21, 14, 0, 0, TimeSpan.Zero)));
        Assert.That(row.Media, Is.EqualTo(new MediaFacts(TimeSpan.FromSeconds(402), "H.264", "AAC", 30, 1920, 1080)));
        Assert.That(row.RejectionReason, Is.Null);
    }

    [Test]
    public async Task A_rejected_project_shows_its_reason_and_no_media()
    {
        // Arrange
        const string reason = "This recording is outside the supported format. Variable frame rate detected. The supported format needs a constant 30 fps.";
        Add("owner-1", "Q&A batch 2", SourceState.Rejected, Utc(20, 17), s => s.Rejection = reason);

        // Act
        var row = Expect.Single(await List("owner-1"));

        // Assert
        Assert.That(row.State, Is.EqualTo(SourceState.Rejected));
        Assert.That(row.RejectionReason, Is.EqualTo(reason));
        Assert.That(row.Media, Is.Null);
    }

    [Test]
    public async Task A_ready_project_carries_its_id_and_links_to_its_source()
    {
        // Arrange
        var id = Add("owner-1", "Lesson 4", SourceState.Ready, Utc(21, 14));

        // Act
        var row = Expect.Single(await List("owner-1"));

        // Assert
        Assert.That(row.Id, Is.EqualTo(id));
        Assert.That(row.ReviewUrl, Is.EqualTo($"/Projects/{id}/Review"));
    }

    [Test]
    public async Task A_rejected_project_has_no_review_link()
    {
        // Arrange
        var id = Add("owner-1", "Q&A batch 2", SourceState.Rejected, Utc(20, 17), s => s.Rejection = "Variable frame rate detected.");

        // Act
        var row = Expect.Single(await List("owner-1"));

        // Assert
        Assert.That(row.Id, Is.EqualTo(id));
        Assert.That(row.ReviewUrl, Is.Null);
    }

    [Test]
    public async Task A_ready_project_without_suggestions_has_no_pending_count()
    {
        // Arrange
        Add("owner-1", "Lesson 4", SourceState.Ready, Utc(21, 14));

        // Act and assert
        Assert.That(Expect.Single(await List("owner-1")).Pending, Is.Null);
    }

    [Test]
    public async Task Pending_counts_the_suggestions_the_newest_plan_has_not_decided()
    {
        var project = Add("owner-1", "Lesson 4", SourceState.Ready, Utc(21, 14));
        var decided = AddCandidate(project);
        AddCandidate(project);
        AddCandidate(project);
        AddPlan(project, 1, decided);

        Assert.That(Expect.Single(await List("owner-1")).Pending, Is.EqualTo(2));
    }

    [Test]
    public async Task Pending_is_zero_when_every_suggestion_is_decided()
    {
        var project = Add("owner-1", "Lesson 4", SourceState.Ready, Utc(21, 14));
        var first = AddCandidate(project);
        var second = AddCandidate(project);
        AddPlan(project, 1, first, second);

        Assert.That(Expect.Single(await List("owner-1")).Pending, Is.EqualTo(0));
    }

    [Test]
    public async Task Pending_ignores_superseded_suggestions_and_older_plan_decisions()
    {
        var project = Add("owner-1", "Lesson 4", SourceState.Ready, Utc(21, 14));
        var live = AddCandidate(project);
        AddCandidate(project, superseded: true);
        AddPlan(project, 1, live);   // decided in a superseded plan
        AddPlan(project, 2);         // the newest plan decides nothing

        Assert.That(Expect.Single(await List("owner-1")).Pending, Is.EqualTo(1));
    }

    [Test]
    public async Task An_owner_renames_their_own_project_and_no_one_elses()
    {
        var mine = Add("owner-1", "Lesson 4", SourceState.Ready, Utc(21, 14));
        var theirs = Add("owner-2", "Their lesson", SourceState.Ready, Utc(21, 15));

        using (var db = NewDb())
        {
            Assert.That(await new ProjectList(db).RenameAsync("owner-1", mine, "Lesson 4 final"), Is.EqualTo(RenameOutcome.Renamed));
            Assert.That(await new ProjectList(db).RenameAsync("owner-1", theirs, "Taken over"), Is.EqualTo(RenameOutcome.NotFound));
        }

        Assert.That(Expect.Single(await List("owner-1")).Title, Is.EqualTo("Lesson 4 final"));
        Assert.That(Expect.Single(await List("owner-2")).Title, Is.EqualTo("Their lesson"));
    }

    [Test]
    public async Task A_copy_gets_the_next_free_copy_title()
    {
        Add("owner-1", "Lesson 4", SourceState.Ready, Utc(21, 14));
        Add("owner-1", "Lesson 4 (copy)", SourceState.Ready, Utc(21, 15));
        Add("owner-2", "Lesson 4 (copy 2)", SourceState.Ready, Utc(21, 16));   // someone else's titles do not count

        using var db = NewDb();
        var list = new ProjectList(db);
        Assert.That(await list.CopyTitleAsync("owner-1", "Lesson 4"), Is.EqualTo("Lesson 4 (copy 2)"));
        Assert.That(await list.CopyTitleAsync("owner-1", "Lesson 4 (copy)"), Is.EqualTo("Lesson 4 (copy 2)"));
        Assert.That((await list.CopyTitleAsync("owner-1", new string('a', 250))).Length, Is.EqualTo(RoughCut.Web.Media.ImportService.TitleMaxLength));
    }

    [Test]
    public void The_app_provides_the_project_list()
    {
        using var factory = new TestApp();
        using var scope = factory.Services.CreateScope();

        Assert.That(scope.ServiceProvider.GetRequiredService<ProjectList>(), Is.Not.Null);
    }
}
