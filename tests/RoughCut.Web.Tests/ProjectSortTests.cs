using AngleSharp.Html.Parser;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// The Projects page's sort: a hand-written merge sort, by date or title, either way.
public sealed class ProjectSortTests
{
    static readonly DateTimeOffset Day = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    static ProjectSummary P(string title, int day) => new(title, SourceState.Ready, Day.AddDays(day));

    static readonly ProjectSummary[] Projects = [P("Lesson 10", 2), P("intro", 3), P("Lesson 2", 1)];

    [TestCase("date", "desc", new[] { "intro", "Lesson 10", "Lesson 2" })]
    [TestCase("date", "asc", new[] { "Lesson 2", "Lesson 10", "intro" })]
    [TestCase("title", "asc", new[] { "intro", "Lesson 2", "Lesson 10" })]
    [TestCase("title", "desc", new[] { "Lesson 10", "Lesson 2", "intro" })]
    [TestCase(null, null, new[] { "intro", "Lesson 10", "Lesson 2" })]
    [TestCase("nonsense", "asc", new[] { "intro", "Lesson 10", "Lesson 2" })]
    public void Projects_are_sorted_by_the_chosen_key_and_direction(string? sort, string? dir, string[] expected)
    {
        // Act
        var sorted = ProjectSort.Apply(Projects, ProjectOrder.Parse(sort, dir));

        // Assert
        Assert.That(sorted.Select(p => p.Title), Is.EqualTo(expected));
    }

    [TestCase("asc")]
    [TestCase("desc")]
    public void Equal_titles_keep_their_order_in_both_directions(string dir)
    {
        // Arrange
        ProjectSummary[] same = [P("Same", 5), P("same", 1), P("SAME", 3)];

        // Act
        var sorted = ProjectSort.Apply(same, ProjectOrder.Parse("title", dir));

        // Assert
        Assert.That(sorted, Is.EqualTo(same));
    }

    [Test]
    public void Merge_sort_agrees_with_a_stable_library_sort_for_every_small_length()
    {
        var random = new Random(7);
        for (var length = 0; length <= 65; length++)
        {
            // Arrange: few distinct keys, so there are many ties
            var items = Enumerable.Range(0, length).Select(i => (Key: random.Next(10), Position: i)).ToArray();
            var before = items.ToArray();

            // Act
            var sorted = ProjectSort.MergeSort(items, (a, b) => a.Key.CompareTo(b.Key));

            // Assert
            Assert.That(sorted, Is.EqualTo(before.OrderBy(x => x.Key)), $"length {length}");
            Assert.That(items, Is.EqualTo(before), "the input is not changed");
        }
    }

    [Test]
    public async Task The_page_lists_projects_in_the_chosen_order_and_offers_the_other_direction()
    {
        // Arrange
        using var app = new TestApp(environment: "Development");
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        var client = await app.SignedInClientAsync("owner@example.com", "Correct-horse-9");

        // Act
        var html = await client.GetStringAsync("/preview/projects?sort=title&dir=asc");

        // Assert
        var page = new HtmlParser().ParseDocument(html);
        var titles = page.QuerySelectorAll("#project-list h2").Select(h => h.TextContent.Trim()).ToArray();
        Assert.That(titles, Has.Length.EqualTo(5));
        Assert.That(titles[0], Is.EqualTo("Channel intro retake"));
        Assert.That(titles[^1], Is.EqualTo("Q&A answers, batch 2"));
        var current = page.QuerySelector("[data-pj-sort] a[aria-current=true]")!;
        Assert.That(current.TextContent, Does.Contain("A to Z"));
        Assert.That(current.GetAttribute("href"), Is.EqualTo("/preview/projects?sort=title&dir=desc"));
    }

    [Test]
    public async Task The_owners_own_projects_page_accepts_a_sort()
    {
        // Arrange
        using var app = new TestApp();
        await app.CreateOwnerAsync("owner@example.com", "Correct-horse-9");
        var client = await app.SignedInClientAsync("owner@example.com", "Correct-horse-9");

        // Act
        var response = await client.GetAsync("/Projects?sort=title&dir=desc");

        // Assert
        Assert.That(response.IsSuccessStatusCode, Is.True);
    }
}
