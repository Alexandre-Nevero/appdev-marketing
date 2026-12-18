using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

// The public landing page at / and the anonymous /demo sample flow (editor and final cut), in every environment.
// Everything else stays owner-only, including the real project screens and their sample previews.
public sealed class LandingAndDemoTests
{
    const string SignIn = "/Account/SignIn";

    static HttpClient Anonymous(TestApp app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static async Task<IHtmlDocument> Page(HttpResponseMessage response) =>
        new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

    static async Task HeadOk(HttpClient client, string path)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, path));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"HEAD {path}");
    }

    static string Name(IElement element) =>
        (element.GetAttribute("aria-label") is { Length: > 0 } label ? label : element.TextContent).Trim();

    [TestCase("Development")]
    [TestCase("Production")]
    public async Task The_landing_page_is_public_and_carries_the_interactive_sample(string environment)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync("/");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("#demo [data-lp-demo]"), Is.Not.Null);
        Assert.That(page.QuerySelector("a[href='/demo?fresh=true']"), Is.Not.Null);
        Assert.That(page.QuerySelector($"header a[href='{SignIn}']"), Is.Not.Null);
        Assert.That(page.QuerySelector("nav[aria-label='Main']"), Is.Not.Null);
        Assert.That(page.QuerySelector("link[href*='landing.css']"), Is.Not.Null);
        Assert.That(page.QuerySelector("script[src*='landing.js']"), Is.Not.Null);
        Assert.That(page.Body!.TextContent, Does.Contain("NASA does not endorse Cutlist"));
    }

    [Test]
    public async Task Landing_serves_every_script_image_and_video_from_the_app()
    {
        using var app = new TestApp(environment: "Production");
        var client = Anonymous(app);
        var page = await Page(await client.GetAsync("/"));

        var sources = page.QuerySelectorAll("script[src], img[src], video[src], video[poster], link[rel=stylesheet]")
            .SelectMany(e => new[] { e.GetAttribute("src"), e.GetAttribute("poster"), e.GetAttribute("href") })
            .OfType<string>().ToArray();
        Assert.That(sources, Is.Not.Empty);
        Expect.None(sources, s => s.StartsWith("http", StringComparison.OrdinalIgnoreCase) || s.StartsWith("//", StringComparison.Ordinal));
        foreach (var src in sources.Distinct())
            await HeadOk(client, src.Split('?')[0]);
    }

    // The landing demo is the sample's real repeated take: both takes, each choice naming what it would cut.
    [Test]
    public async Task Landing_demo_offers_both_takes_and_keep_both_without_choosing_for_you()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/"));
        var demo = page.QuerySelector("[data-lp-demo]")!;

        var takes = demo.QuerySelectorAll("[data-take]");
        Assert.That(takes.Select(t => t.GetAttribute("data-take")), Is.EqualTo(["1", "2"]));
        Expect.Each(takes, t => Assert.That(t.GetAttribute("data-fate"), Is.EqualTo("open")));
        var plays = demo.QuerySelectorAll("[data-lp-play]").Select(b => b.GetAttribute("data-lp-play")!).ToArray();
        Assert.That(plays, Has.Length.EqualTo(2));

        var choices = demo.QuerySelectorAll("[data-lp-choose]");
        Assert.That(choices.Select(c => c.TextContent.Trim()), Is.EqualTo(["Use take 1", "Use take 2", "Keep both"]));
        Expect.Each(choices, c => Assert.That(c.GetAttribute("aria-pressed"), Is.EqualTo("false")));
        // Using one take cuts exactly the other one; keeping both cuts nothing.
        Assert.That(choices[0].GetAttribute("data-cut"), Is.EqualTo(plays[1]));
        Assert.That(choices[1].GetAttribute("data-cut"), Is.EqualTo(plays[0]));
        Assert.That(choices[2].GetAttribute("data-cut"), Is.Empty);
        Assert.That(demo.QuerySelector("[data-lp-outcome]")!.TextContent, Is.EqualTo("Nothing is cut until you choose."));
        Assert.That(demo.QuerySelector("[data-lp-runtime]")!.TextContent, Is.EqualTo("01:09.8"));
    }

    [TestCase("/")]
    [TestCase("/demo/export")]
    public async Task One_header_keeps_home_how_it_works_sample_and_sign_in(string path)
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        var header = Expect.Single(page.QuerySelectorAll("header"), h => h.QuerySelector("nav[aria-label='Main']") != null);
        Assert.That(Name(Expect.Single(header.QuerySelectorAll("a[href='/']"))), Does.Contain("Cutlist"));
        var main = Expect.Single(header.QuerySelectorAll("nav[aria-label='Main']"));
        Assert.That(main.QuerySelectorAll("a").Select(a => (a.GetAttribute("href"), a.TextContent.Trim())),
            Is.EqualTo(new[] { ("/#steps", "How it works"), ("/demo?fresh=true", "Sample") }));
        Expect.Single(header.QuerySelectorAll($"a[href='{SignIn}']"));
    }

    // The editor draws its own top bar; in the sample its project menu leads back to the landing page.
    [TestCase("/demo")]
    [TestCase("/demo/source")]
    public async Task The_sample_editor_leads_back_home(string path)
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync(path));

        var back = Expect.Single(page.QuerySelectorAll(".ed-top .ed-project a[href='/']"));
        Assert.That(back.TextContent.Trim(), Is.EqualTo("Back to Cutlist"));
        Assert.That(page.QuerySelector(".ed-top [data-save]")!.TextContent, Does.Contain("Sample · not saved"));
        Assert.That(page.QuerySelector(".ed-top a[data-export]")!.GetAttribute("href"), Does.StartWith("/demo/export"));
    }

    [TestCase("Development", "/demo", "Kelsey Young on Artemis II")]
    [TestCase("Development", "/demo/source", "Kelsey Young on Artemis II")]
    [TestCase("Development", "/demo/export", "Final cut")]
    [TestCase("Development", "/demo/export?d1=t1&d2=removed&state=ready", "Your sample cut is ready")]
    [TestCase("Production", "/demo", "Kelsey Young on Artemis II")]
    [TestCase("Production", "/demo/source", "Kelsey Young on Artemis II")]
    [TestCase("Production", "/demo/export", "Final cut")]
    [TestCase("Production", "/demo/export?d1=t1&d2=removed&state=ready", "Your sample cut is ready")]
    public async Task The_sample_flow_opens_without_sign_in_in_every_environment(string environment, string path, string heading)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("h1")?.TextContent.Trim(), Is.EqualTo(heading));
        Assert.That(page.QuerySelector("main"), Is.Not.Null);
        Assert.That(page.Body!.TextContent, Does.Contain("Sample project."));
        Expect.None(page.QuerySelectorAll("a[href]"), link =>
            link.GetAttribute("href")!.StartsWith("/preview/", StringComparison.Ordinal));
        Assert.That(page.QuerySelector("form[action^='/Projects']"), Is.Null);
        Assert.That(page.QuerySelector("form[method=post]"), Is.Null);
    }

    [Test]
    public async Task The_old_sample_plan_address_opens_the_final_cut_with_the_same_choices()
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync("/demo/plan?d1=t2&d2=kept");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!;
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Is.EqualTo("/demo/export?d1=t2&d2=kept"));
    }

    [Test]
    public async Task Landing_copy_says_cutlist_finds_and_names_the_sample_and_the_sign_in()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/"));

        // BR-001: nothing on the page may say Cutlist removes anything by itself.
        Assert.That(page.QuerySelector("meta[name='description']")?.GetAttribute("content") ?? "", Does.Not.Contain("removes").IgnoreCase);
        Assert.That(page.Body!.TextContent, Does.Not.Contain("removes").IgnoreCase);
        Assert.That(page.QuerySelector("h1")!.TextContent, Is.EqualTo("Clean up your talking videos. Without editing every second."));
        Assert.That(page.Body!.TextContent, Does.Contain("Nothing is removed until you approve it."));
        Expect.Each(page.QuerySelectorAll($"a[href='{SignIn}']").Where(a => a.TextContent.Contains("own video")),
            a => Assert.That(a.TextContent.Trim(), Is.EqualTo("Sign in to use your own video")));
        Assert.That(page.DocumentElement.GetAttribute("data-theme"), Is.EqualTo("dark"));
    }

    [Test]
    public async Task Landing_keeps_how_it_works_privacy_and_no_scroll_hint()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/"));

        Assert.That(Name(Expect.Single(page.QuerySelectorAll("a[href='/#steps']"))), Is.EqualTo("How it works"));
        Assert.That(page.QuerySelectorAll("#steps li h3").Select(h => h.TextContent.Trim()),
            Is.EqualTo(["1 Upload", "2 Review", "3 Approve", "4 Export"]));
        Assert.That(page.QuerySelectorAll("#privacy li h3"), Has.Length.EqualTo(3));
        Assert.That(page.QuerySelector("#privacy")!.TextContent, Does.Contain("The original is never touched"));

        var scrollHint = page.QuerySelectorAll("body *")
            .Where(element => element.Children.Length == 0
                && element.TextContent.Trim().Equals("Scroll", StringComparison.OrdinalIgnoreCase))
            .Select(element => element.LocalName).ToArray();
        Assert.That(scrollHint, Is.Empty);
    }

    [Test]
    public async Task Landing_sample_links_open_the_sample_in_the_editor_undecided()
    {
        using var app = new TestApp(environment: "Production");
        using var client = Anonymous(app);
        var landing = await Page(await client.GetAsync("/"));
        // BR-001/BR-004: the sample opens undecided, so no earlier choice is presented as made for you.
        var links = landing.QuerySelectorAll("a[href]")
            .Where(link => link.TextContent.Trim() is "Sample" or "Try the sample").ToArray();
        foreach (var label in new[] { "Sample", "Try the sample" })
            Assert.That(links.Any(link => link.TextContent.Trim() == label), Is.True, $"No '{label}' link on the landing page.");
        Expect.Each(links, link => Assert.That(link.GetAttribute("href"), Is.EqualTo("/demo?fresh=true")));

        var editor = await Page(await client.GetAsync(links[0].GetAttribute("href")));
        Assert.That(editor.QuerySelector("[data-editor]")!.GetAttribute("data-live"), Is.EqualTo("false"));
        Assert.That(editor.QuerySelector("video[data-video]")?.GetAttribute("src"), Is.EqualTo("/media/sample/sample.mp4"));
        Assert.That(editor.QuerySelector("input[type='file']"), Is.Null);
        var articles = editor.QuerySelectorAll("article[data-detail]");
        Assert.That(articles, Has.Count.EqualTo(2));
        Expect.Each(articles, article => Assert.That(article.GetAttribute("data-value"), Is.EqualTo("pending")));
        // In the sample each choice is a plain link that keeps the decision in the address.
        Assert.That(editor.QuerySelector("article[data-detail='1'] a[href*='d1=t1']"), Is.Not.Null);
        Assert.That(editor.QuerySelector("article[data-detail='1'] a[href*='d1=later']"), Is.Not.Null);
    }

    // The sample review opens on the first suggestion still to decide, not always suggestion 1.
    [TestCase("d1=t1&d2=pending", "2", "pending", "1", "t1")]
    [TestCase("d1=kept&d2=pending", "2", "pending", "1", "kept")]
    [TestCase("d1=t2&d2=pending", "2", "pending", "1", "t2")]
    [TestCase("d1=pending&d2=removed", "1", "pending", "2", "removed")]
    [TestCase("d1=pending&d2=kept", "1", "pending", "2", "kept")]
    public async Task Sample_review_opens_the_first_suggestion_still_to_decide(string choices,
        string shown, string shownValue, string hidden, string hiddenValue)
    {
        using var app = new TestApp(environment: "Development");
        var response = await Anonymous(app).GetAsync($"/demo/source?{choices}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        var open = Expect.Single(page.QuerySelectorAll("article[data-detail]:not([hidden])"));
        Assert.That(open.GetAttribute("data-detail"), Is.EqualTo(shown));
        Assert.That(open.GetAttribute("data-value"), Is.EqualTo(shownValue));
        var closed = page.QuerySelector($"article[data-detail='{hidden}']");
        Assert.That(closed, Is.Not.Null);
        Assert.That(closed.HasAttribute("hidden"), Is.True);
        Assert.That(closed.GetAttribute("data-value"), Is.EqualTo(hiddenValue));
    }

    // Every decided sample opens the final cut with the runtime of the choices made, not yet exported.
    [TestCase("d1=t1&d2=kept", "01:06.3")]
    [TestCase("d1=t1&d2=removed", "00:59.8")]
    [TestCase("d1=t2&d2=kept", "01:06.0")]
    [TestCase("d1=t2&d2=removed", "00:59.5")]
    [TestCase("d1=kept&d2=removed", "01:03.3")]
    public async Task Sample_final_cut_shows_the_decided_runtime_before_export(string choices, string runtime)
    {
        using var app = new TestApp(environment: "Development");
        var response = await Anonymous(app).GetAsync($"/demo/export?{choices}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("h1")!.TextContent.Trim(), Is.EqualTo("Final cut"));
        Assert.That(page.QuerySelector(".fc-numbers")!.TextContent, Does.Contain(runtime));
        Assert.That(page.QuerySelector("a[download]"), Is.Null);
        Assert.That(page.QuerySelector("a[href*='state=ready']")!.TextContent.Trim(), Is.EqualTo("Export video"));
    }

    [TestCase("d1=t1&d2=kept", "/media/sample/cuts/cut-d1t1-d2kept.mp4")]
    [TestCase("d1=t2&d2=removed", "/media/sample/cuts/cut-d1t2-d2removed.mp4")]
    public async Task Sample_export_downloads_the_cut_that_matches_the_choices(string choices, string cut)
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);
        var draft = await Page(await client.GetAsync($"/demo/export?{choices}"));
        var exportHref = draft.QuerySelector("a[href*='state=ready']")!.GetAttribute("href")!;
        Assert.That(exportHref, Does.StartWith("/demo/export"));
        Assert.That(exportHref, Does.Contain(choices));

        var export = await Page(await client.GetAsync(exportHref));
        Assert.That(export.QuerySelector("h1")!.TextContent.Trim(), Is.EqualTo("Your sample cut is ready"));
        Assert.That(export.QuerySelector("a[download]")!.GetAttribute("href"), Is.EqualTo(cut));
        Assert.That(export.QuerySelector("video[data-fc-video]")!.GetAttribute("src"), Is.EqualTo(cut));
        await HeadOk(client, cut);
    }

    [Test]
    public async Task Sample_with_open_suggestions_asks_before_export()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/demo/export?d1=t1&d2=pending"));

        Assert.That(page.Body!.TextContent, Does.Contain("Suggestions still open"));
        Assert.That(page.QuerySelector("a[href*='state=ready']"), Is.Null);
        var keep = page.QuerySelectorAll("a").Single(a => a.TextContent.Trim() == "Keep them as they are");
        Assert.That(keep.GetAttribute("href"), Does.Contain("d2=kept"));
        Assert.That(keep.GetAttribute("href"), Does.Contain("d1=t1"));
    }

    [Test]
    public async Task The_sample_download_offers_the_way_to_real_footage()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/demo/export"));

        var wayIn = page.QuerySelector($".fc-own a[href='{SignIn}']");
        Assert.That(wayIn, Is.Not.Null);
        Assert.That(wayIn!.TextContent, Does.Contain("Use my own video"));
    }

    [Test]
    public async Task The_sample_accepts_no_posts()
    {
        using var app = new TestApp(environment: "Development");
        var response = await Anonymous(app).PostAsync("/demo/plan", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["reviewed"] = "true" }));

        // There is no sample POST route, so the request falls through to the owner-only app.
        Assert.That(response.IsSuccessStatusCode, Is.False);
        if (response.StatusCode == HttpStatusCode.Redirect)
        {
            var location = response.Headers.Location!;
            Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Does.StartWith(SignIn));
        }
    }

    [Test]
    public async Task Both_kept_sample_leaves_nothing_to_remove()
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);

        foreach (var path in new[] { "/demo/export?d1=kept&d2=kept", "/demo/export?d1=kept&d2=kept&state=ready" })
        {
            var response = await client.GetAsync(path);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
            var page = await Page(response);
            Assert.That(page.Body!.TextContent, Does.Contain("Your cut is the whole recording"), path);
            Assert.That(page.QuerySelector("a[download]"), Is.Null, path);
        }
        var done = await Page(await client.GetAsync("/demo/export?d1=kept&d2=kept&state=ready"));
        Assert.That(done.QuerySelector("h1")!.TextContent.Trim(), Is.EqualTo("Nothing comes out"));
    }

    [Test]
    public async Task Sign_in_keeps_the_form_contract_with_labels_autocomplete_and_no_video()
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync($"{SignIn}?returnUrl=%2FProjects");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        var form = Expect.Single(page.QuerySelectorAll($"form[method=post][action='{SignIn}']"));
        var token = Expect.Single(form.QuerySelectorAll("input[name='__RequestVerificationToken']"));
        Assert.That(token.GetAttribute("value"), Is.Not.Empty);
        var returnUrl = Expect.Single(form.QuerySelectorAll("input[name='ReturnUrl']"));
        Assert.That(returnUrl.GetAttribute("value"), Is.EqualTo("/Projects"));

        var fields = new[]
        {
            (Name: "UserName", Label: "Username", Autocomplete: "username"),
            (Name: "Password", Label: "Password", Autocomplete: "current-password"),
        };
        foreach (var field in fields)
        {
            var input = Expect.Single(form.QuerySelectorAll($"input[name='{field.Name}']"));
            var id = input.GetAttribute("id");
            Assert.That(id, Is.Not.Empty, field.Name);
            Assert.That(page.QuerySelector($"label[for='{id}']")?.TextContent.Trim(), Is.EqualTo(field.Label), field.Name);
            Assert.That(input.GetAttribute("autocomplete"), Is.EqualTo(field.Autocomplete), field.Name);
        }

        Assert.That(page.QuerySelectorAll("video"), Is.Empty);
        Assert.That(page.QuerySelectorAll("[autoplay]"), Is.Empty);
    }

    [TestCase("/Projects")]
    [TestCase("/Setup")]
    [TestCase("/Projects/{0}/Review")]
    [TestCase("/Projects/{0}/Plan")]
    [TestCase("/Projects/{0}/Export")]
    public async Task The_real_workspace_still_needs_sign_in(string path)
    {
        using var app = new TestApp(environment: "Development");
        var response = await Anonymous(app).GetAsync(string.Format(path, Guid.NewGuid()));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!;
        Assert.That(location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString, Does.StartWith(SignIn));
    }
}
