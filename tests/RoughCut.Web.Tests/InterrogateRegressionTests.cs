using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;

namespace RoughCut.Web.Tests;

// Regression tests for the seven /interrogate findings: export state, cancel authority, Ready-only render,
// drawn manual cuts, cleanup retry page, the signed-in Setup owner, and untimed transcript lines.
public sealed class InterrogateRegressionTests
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    const string SecondEmail = "second@example.com";

    // The background worker is removed so seeded Running/Queued jobs stay deterministic: its startup
    // recovery would otherwise race SeedJob and mark a freshly seeded Running job Failed.
    readonly TestApp app = new(services =>
        services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
    HttpClient client = null!;
    string owner = "";

    [SetUp]
    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync(Email, Password);
        app.WithDb(db => owner = db.Users.Single().Id);
        client = await app.SignedInClientAsync(Email, Password);
    }

    [TearDown]
    public Task DisposeAsync()
    {
        client.Dispose();
        app.Dispose();
        return Task.CompletedTask;
    }

    async Task<T> Use<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider);
    }

    Project SeedProject(string ownerId, SourceState state = SourceState.Ready, Source? source = null)
    {
        var project = new Project { OwnerId = ownerId, Title = "Test project", State = state };
        var row = source ?? new Source
        {
            DisplayName = "recording.mp4", Sha256 = new string('a', 64), DurationMs = 6000, Bytes = 10,
            StoredPath = Path.Combine(app.Root, "sources", project.Id.ToString("N"), "original.mp4"),
        };
        row.ProjectId = project.Id;
        app.WithDb(db =>
        {
            db.Projects.Add(project);
            db.Sources.Add(row);
            db.SaveChanges();
        });
        return project;
    }

    JobRecord SeedJob(Project project, string ownerId, JobState state = JobState.Running)
    {
        var job = new JobRecord
        {
            ProjectId = project.Id, OwnerId = ownerId, Type = JobType.Render, RequestKey = "render:seed", State = state,
        };
        app.WithDb(db =>
        {
            db.Jobs.Add(job);
            db.SaveChanges();
        });
        return job;
    }

    async Task<IDocument> Page(string path) =>
        new HtmlParser().ParseDocument(await client.GetStringAsync(path));

    static string Token(IDocument page) =>
        page.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

    // 1. An older approval's succeeded render must never describe a newly approved plan.
    [Test]
    public async Task An_older_approvals_succeeded_render_does_not_make_a_new_approval_show_ready()
    {
        var project = SeedProject(owner).Id;

        var first = (await Use(s => s.GetRequiredService<PlanService>().RemoveAsync(owner, project, 0, 0, 1000))).Plan!;
        var firstApproval = (await Use(s => s.GetRequiredService<PlanService>()
            .ApproveAsync(owner, project, first.Revision, first.Digest, reviewed: true))).ApprovalId!.Value;

        // History: the first approval rendered successfully and published an export.
        app.WithDb(db =>
        {
            var job = new JobRecord
            {
                ProjectId = project, OwnerId = owner, Type = JobType.Render,
                RequestKey = ExportService.RequestKey(first.Digest), State = JobState.Succeeded,
            };
            db.Jobs.Add(job);
            db.Exports.Add(new ExportRecord
            {
                ProjectId = project, JobId = job.Id, ApprovalId = firstApproval, PlanRevision = first.Revision,
                Digest = first.Digest, OutputMs = 5000, Folder = Path.Combine(app.Root, "exports", job.Id.ToString("N")),
            });
            db.SaveChanges();
        });

        var second = (await Use(s => s.GetRequiredService<PlanService>()
            .RemoveAsync(owner, project, first.Revision, 0, 2000))).Plan!;
        var secondApproval = (await Use(s => s.GetRequiredService<PlanService>()
            .ApproveAsync(owner, project, second.Revision, second.Digest, reviewed: true))).ApprovalId!.Value;

        var html = await client.GetStringAsync($"/Projects/{project}/Export");

        Assert.That(html, Does.Not.Contain("Your video is ready"));
        Assert.That(html, Does.Not.Contain("/Exports/"));   // the first approval's file is not offered
        Assert.That(html, Does.Contain("Export video"));
        Assert.That(html, Does.Contain($"name=\"expectedRevision\" value=\"{second.Revision}\""));
        Assert.That(secondApproval, Is.Not.EqualTo(firstApproval));
    }

    // 2. A job can only be cancelled through its own project, and only by its owner.
    [Test]
    public async Task Cancelling_another_projects_job_is_not_found_and_leaves_it_untouched()
    {
        var jobProject = SeedProject(owner);
        var otherProject = SeedProject(owner);
        var job = SeedJob(jobProject, owner);
        var token = Token(await Page("/Projects"));

        var wrongProject = await client.PostAsync($"/Projects/{otherProject.Id}/Jobs/{job.Id}/Cancel",
            Form(token));

        Assert.That(wrongProject.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        app.WithDb(db => Assert.That(db.Jobs.AsNoTracking().Single(j => j.Id == job.Id).State, Is.EqualTo(JobState.Running)));

        var stranger = await AddUserAsync(SecondEmail);
        var strangersProject = SeedProject(stranger);
        var strangerJob = SeedJob(strangersProject, stranger);

        var wrongOwner = await client.PostAsync($"/Projects/{strangersProject.Id}/Jobs/{strangerJob.Id}/Cancel",
            Form(token));

        Assert.That(wrongOwner.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        app.WithDb(db => Assert.That(db.Jobs.AsNoTracking().Single(j => j.Id == strangerJob.Id).State, Is.EqualTo(JobState.Running)));
    }

    // 3. Manual cuts are drawn as removed pieces, and overlapping marks never exceed the source length.
    [Test]
    public async Task Manual_cuts_are_drawn_as_removed_pieces_and_overlaps_never_exceed_the_source()
    {
        var manualOnly = new ReviewScreen
        {
            Title = "t", Plan = 1, SourceMs = 10000, ManualRemoved = [new TimeRange(2000, 3000)],
            Suggestions = [new Suggestion(1, SuggestionKind.QuietSection, new TimeRange(1000, 1500), Decision.Pending, "r")],
        };

        Expect.Some(manualOnly.Pieces(), p => p.Suggestion is null && p.Decision == "removed"
            && p.Range == new TimeRange(2000, 3000));
        Assert.That(manualOnly.Pieces().Sum(p => p.Range.Length), Is.EqualTo(manualOnly.SourceMs));

        var overlapping = new ReviewScreen
        {
            Title = "t", Plan = 1, SourceMs = 10000, ManualRemoved = [new TimeRange(2000, 3000)],
            Suggestions =
            [
                new Suggestion(1, SuggestionKind.QuietSection, new TimeRange(1000, 4000), Decision.Pending, "r"),
                new Suggestion(2, SuggestionKind.QuietSection, new TimeRange(3500, 5000), Decision.Pending, "r"),
            ],
        };

        var pieces = overlapping.Pieces();
        Assert.That(pieces.Sum(p => p.Range.Length), Is.EqualTo(overlapping.SourceMs));
        Expect.Each(pieces, p => Assert.That(p.Range.Length > 0 && p.Range.End <= overlapping.SourceMs, Is.True));

        // The live strip draws a manual cut as a cut piece, without a suggestion number.
        var project = SeedProject(owner).Id;
        app.WithDb(db =>
        {
            db.PlanRevisions.Add(new PlanRevision
            {
                ProjectId = project, Number = 1, Removed = [new PlanCut { StartMs = 2000, EndMs = 3000 }],
            });
            db.SaveChanges();
        });

        var page = await Page($"/Projects/{project}/Review");

        Expect.Some(page.QuerySelectorAll(".ed-mark"), s => s.GetAttribute("data-state") == "removed" && s.GetAttribute("data-kind") == "manual" && s.GetAttribute("data-manual") == "2000,3000");
    }

    // 4. A cleanup that cannot finish answers 409 with the retry page, not a bare text conflict.
    [Test]
    public async Task A_failed_cleanup_renders_the_retry_page_with_409()
    {
        var folder = Directory.CreateTempSubdirectory("roughcut-held-").FullName;
        var original = Path.Combine(folder, "original.mp4");
        await File.WriteAllTextAsync(original, "held bytes");
        var project = SeedProject(owner, source: new Source
        {
            DisplayName = "recording.mp4", Sha256 = new string('a', 64),
            DurationMs = 6000, StoredPath = original,
        }).Id;

        using (File.Open(original, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var response = await client.PostAsync($"/Projects/{project}/Delete", Form(Token(await Page("/Projects")), confirm: "true"));
            var html = await response.Content.ReadAsStringAsync();

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(html, Does.Contain("Access is blocked, but cleanup is not finished. Retry cleanup."));
            Assert.That(html, Does.Contain("Retry cleanup"));
        }

        Directory.Delete(folder, recursive: true);
    }

    // 5. Only a Ready project can be rendered; an owned Rejected project is a plain 404.
    [Test]
    public async Task Rendering_an_owned_rejected_project_is_not_found()
    {
        // Arrange
        var project = SeedProject(owner, SourceState.Rejected).Id;

        // Act
        var response = await client.PostAsync($"/Projects/{project}/Export/Render",
            Form(Token(await Page("/Projects")), approvalId: Guid.NewGuid().ToString()));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        app.WithDb(db => Assert.That(db.Jobs.Where(j => j.Type == JobType.Render), Is.Empty));
    }

    // 6. Setup names the signed-in account (in the account menu), never whichever account happens to be first in AspNetUsers.
    [Test]
    public async Task Setup_shows_the_signed_in_users_email()
    {
        // Arrange
        await AddUserAsync(SecondEmail);
        using var second = await app.SignedInClientAsync(SecondEmail, Password);

        // Act
        var html = await second.GetStringAsync("/Setup");

        // Assert
        Assert.That(html, Does.Contain($"Signed in as <strong>{SecondEmail}</strong>"));
        Assert.That(html, Does.Not.Contain(Email));
    }

    // 7. Untimed transcript lines stay readable and never show an invented 00:00.0.
    [Test]
    public async Task Untimed_transcript_lines_keep_their_words_without_a_fake_timestamp()
    {
        // Arrange
        var project = SeedProject(owner).Id;
        app.WithDb(db =>
        {
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "m", Language = "en",
                Timing = "approximate",
                Lines =
                [
                    new TranscriptLine
                    {
                        Index = 0, StartMs = null, EndMs = null, Available = false,
                        RawText = "Hmm, lost the place.", Text = "Hmm, lost the place.",
                    },
                    new TranscriptLine
                    {
                        Index = 1, StartMs = 1000, EndMs = 2000, Available = true,
                        RawText = "Back on track.", Text = "Back on track.",
                    },
                ],
            });
            db.SaveChanges();
        });

        // Act
        var html = await client.GetStringAsync($"/Projects/{project}/Review");

        // Assert
        Assert.That(html, Does.Contain("Hmm, lost the place."));
        Assert.That(html, Does.Contain("Timing unavailable"));
        Assert.That(html, Does.Contain("Timing uncertain"));
        Assert.That(html, Does.Contain("Back on track."));
        Assert.That(html, Does.Not.Contain(">00:00.0</button>"));   // no line gets a made-up start time
    }

    async Task<string> AddUserAsync(string email)
    {
        using var scope = app.Services.CreateScope();
        var created = await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>()
            .CreateAsync(new IdentityUser { UserName = email, Email = email }, Password);
        Assert.That(created.Succeeded, Is.True, string.Join(" ", created.Errors.Select(e => e.Description)));
        return scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.Single(u => u.Email == email).Id;
    }

    static FormUrlEncodedContent Form(string token, string? confirm = null, string? approvalId = null)
    {
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        if (confirm is not null) fields["confirm"] = confirm;
        if (approvalId is not null) fields["approvalId"] = approvalId;
        return new FormUrlEncodedContent(fields);
    }
}

