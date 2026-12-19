using System.Net;
using AngleSharp.Html.Parser;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// 2026-12 backend audit, issue 11: a form value that is missing or cannot be read must refuse the edit. MVC binds
// an unreadable "abc" for a long as 0, so without a check a removal posted as start=abc, end=5000 removes [0, 5000).
public sealed class FormBindingTests
{
    const string Owner = "owner";
    const string Password = "Correct-horse-9";

    readonly TestApp app = new(services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
    readonly Guid project = Guid.NewGuid();
    HttpClient client = null!;
    string token = "";

    [SetUp]
    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync(Owner, Password);
        app.WithDb(db =>
        {
            var owner = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "lesson.mp4", Sha256 = new string('a', 64), DurationMs = 6000 });
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "model.bin", Language = "en", Timing = "approximate",
                Lines = [new TranscriptLine { Index = 0, StartMs = 0, EndMs = 3000, Available = true, RawText = "First.", Text = "First." }],
            });
            db.SaveChanges();
        });
        client = await app.SignedInClientAsync(Owner, Password);
        var page = new HtmlParser().ParseDocument(await client.GetStringAsync("/Projects"));
        token = page.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
    }

    [TearDown]
    public Task DisposeAsync()
    {
        client.Dispose();
        app.Dispose();
        return Task.CompletedTask;
    }

    async Task PostAsync(string path, params (string Name, string Value)[] fields)
    {
        var form = fields.Select(f => new KeyValuePair<string, string>(f.Name, f.Value))
            .Append(new("__RequestVerificationToken", token));
        using var response = await client.PostAsync($"/Projects/{project}/{path}", new FormUrlEncodedContent(form));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));   // refused like any other ERR-001, not a crash
    }

    T Count<T>(Func<ApplicationDbContext, T> read)
    {
        T value = default!;
        app.WithDb(db => value = read(db));
        return value;
    }

    [TestCase("abc", "5000")]
    [TestCase("", "5000")]
    [TestCase("1000", "5e3")]
    public async Task An_unreadable_removal_range_removes_nothing(string start, string end)
    {
        // Act
        await PostAsync("Plan/Remove", ("expectedRevision", "0"), ("startMs", start), ("endMs", end));

        // Assert
        Assert.That(Count(db => db.PlanRevisions.Count()), Is.EqualTo(0));
    }

    [Test]
    public async Task A_removal_without_a_start_removes_nothing()
    {
        // Act
        await PostAsync("Plan/Remove", ("expectedRevision", "0"), ("endMs", "5000"));

        // Assert
        Assert.That(Count(db => db.PlanRevisions.Count()), Is.EqualTo(0));
    }

    [Test]
    public async Task A_removal_without_an_expected_revision_removes_nothing()
    {
        // Act
        await PostAsync("Plan/Remove", ("startMs", "1000"), ("endMs", "2000"));

        // Assert
        Assert.That(Count(db => db.PlanRevisions.Count()), Is.EqualTo(0));
    }

    [Test]
    public async Task A_correction_of_an_unreadable_line_changes_nothing()
    {
        // Act
        await PostAsync("Source/Transcript/Correct", ("expectedRevision", "1"), ("lineIndex", "first"), ("text", "Changed."));

        // Assert
        Assert.That(Count(db => db.TranscriptRevisions.Count()), Is.EqualTo(1));
    }

    [Test]
    public async Task Take_lists_of_different_lengths_confirm_no_section()
    {
        // Act
        // Three starts, two ends: pairing them up would silently drop a take.
        await PostAsync("Source/Sections", ("startMs", "0"), ("startMs", "2000"), ("startMs", "4000"),
            ("endMs", "1000"), ("endMs", "3000"));

        // Assert
        Assert.That(Count(db => db.Sections.Count()), Is.EqualTo(0));
    }

    [Test]
    public async Task An_unreadable_take_confirms_no_section()
    {
        // Act
        await PostAsync("Source/Sections", ("startMs", "0"), ("startMs", "two"), ("endMs", "1000"), ("endMs", "3000"));

        // Assert
        Assert.That(Count(db => db.Sections.Count()), Is.EqualTo(0));
    }

    [Test]
    public async Task Unreadable_detector_settings_are_refused_not_replaced_by_defaults()
    {
        // Act
        await PostAsync("Source/Analyze", ("thresholdDbfs", "loud"), ("minimumMs", "1500"), ("handleMs", "300"));

        // Assert
        Assert.That(Count(db => db.Jobs.Count()), Is.EqualTo(0));
    }

    [TestCase("one", "1000-2000|3000-4000")]
    [TestCase("1", "")]
    [TestCase("1", "1000-2000")]
    [TestCase("1", "not-a-key")]
    public async Task An_unreadable_proposal_confirmation_confirms_no_section(string revision, string key)
    {
        // Act
        await PostAsync("Source/Proposals", ("transcriptRevision", revision), ("key", key));

        // Assert
        Assert.That(Count(db => db.Sections.Count()), Is.EqualTo(0));
        Assert.That(Count(db => db.Candidates.Count()), Is.EqualTo(0));
    }

    [Test]
    public async Task Readable_values_still_work()
    {
        await PostAsync("Plan/Remove", ("expectedRevision", "0"), ("startMs", "1000"), ("endMs", "2000"));
        await PostAsync("Source/Sections", ("startMs", "0"), ("startMs", "4000"), ("endMs", "1000"), ("endMs", "5000"));

        Assert.That(Count(db => db.PlanRevisions.Count()), Is.EqualTo(2));   // the removal, then the grouping change
        Assert.That(Count(db => db.Sections.Count()), Is.EqualTo(1));
    }
}
