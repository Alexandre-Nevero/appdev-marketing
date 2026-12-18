using System.Net;
using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RoughCut.Web.Tests;

// Phase 3: the public landing page at / and the anonymous /demo sample flow, in every environment.
// Everything else stays owner-only, including the real project screens and their sample previews.
public sealed class LandingAndDemoTests
{
    const string SignIn = "/Account/SignIn";

    static HttpClient Anonymous(TestApp app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    static async Task<IHtmlDocument> Page(HttpResponseMessage response) =>
        new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

    static async Task<(string Url, string Token)> DraftApproveForm(HttpClient client, string choices)
    {
        var draft = await Page(await client.GetAsync($"/demo/plan?{choices}"));
        var form = draft.QuerySelector("form[data-approve-form]")!;
        Assert.That(form, Is.Not.Null);
        return (form.GetAttribute("action")!,
            form.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!);
    }

    static FormUrlEncodedContent ApprovalPayload(string token, bool acknowledged)
    {
        var payload = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["reviewed"] = "true",
        };
        if (acknowledged) payload["acknowledged"] = "1";
        return new FormUrlEncodedContent(payload);
    }

    static async Task HeadOk(HttpClient client, string path)
    {
        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, path));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"HEAD {path}");
    }

    static string Name(IElement element) =>
        (element.GetAttribute("aria-label") is { Length: > 0 } label ? label : element.TextContent).Trim();

    [TestCase("Development")]
    [TestCase("Production")]
    public async Task The_landing_page_is_public_and_carries_the_dimension_chrome(string environment)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync("/");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("section[data-dim]"), Is.Not.Null);
        Assert.That(page.QuerySelector("a[href='/demo?fresh=true']"), Is.Not.Null);
        Assert.That(page.QuerySelector($"a[href='{SignIn}']"), Is.Not.Null);
        Assert.That(page.QuerySelector($"nav[aria-label='Main'] a[href='{SignIn}']"), Is.Not.Null);
        Assert.That(page.QuerySelector("link[href*='dimension.css']"), Is.Not.Null);
        Assert.That(page.QuerySelector("link[href*='dimension-site.css']"), Is.Not.Null);
        Assert.That(page.Body!.TextContent, Does.Contain("NASA does not endorse Cutlist"));
    }

    [TestCase("/")]
    [TestCase("/demo")]
    [TestCase("/demo/source")]
    [TestCase(SignIn)]
    public async Task One_header_keeps_home_and_sign_in_in_place_as_sample_navigation_changes(string path)
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        var header = Expect.Single(page.QuerySelectorAll("header"), h => h.QuerySelector("nav[aria-label='Main']") != null);
        var home = Expect.Single(header.QuerySelectorAll("a[href='/']"));
        Assert.That(Name(home), Does.Contain("Cutlist"));
        var main = Expect.Single(header.QuerySelectorAll("nav[aria-label='Main']"));
        if (path == SignIn)
            Assert.That(Expect.Single(main.QuerySelectorAll("span[aria-current='page']")).TextContent.Trim(), Is.EqualTo("Sign in"));
        else
            Expect.Single(main.QuerySelectorAll($"a[href='{SignIn}']"));
        if (path.StartsWith("/demo", StringComparison.Ordinal))
            Expect.Single(header.QuerySelectorAll("nav[aria-label='Editing steps']"));
        else
            Expect.Single(header.QuerySelectorAll("a[href^='/demo']"));
    }

    [TestCase("Development", "/demo", "Sample video", "Sample project.")]
    [TestCase("Development", "/demo/source", "Review suggestions", "Sample project.")]
    [TestCase("Development", "/demo/plan", "Check your cut", "Sample project.")]
    [TestCase("Development", "/demo/export", "Your sample cut is ready", "Sample project.")]
    [TestCase("Production", "/demo", "Sample video", "Sample project.")]
    [TestCase("Production", "/demo/source", "Review suggestions", "Sample project.")]
    [TestCase("Production", "/demo/plan", "Check your cut", "Sample project.")]
    [TestCase("Production", "/demo/export", "Your sample cut is ready", "Sample project.")]
    public async Task The_sample_flow_opens_without_sign_in_in_every_environment(string environment, string path,
        string heading, string note)
    {
        using var app = new TestApp(environment: environment);
        var response = await Anonymous(app).GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("main h1")?.TextContent.Trim(), Is.EqualTo(heading));
        Assert.That(page.Body!.TextContent, Does.Contain(note));
        Expect.None(page.QuerySelectorAll("a[href]"), link =>
            link.GetAttribute("href")!.StartsWith("/preview/", StringComparison.Ordinal));
        Assert.That(page.QuerySelector("form[action^='/Projects']"), Is.Null);
    }

    [Test]
    public async Task Landing_copy_says_cutlist_finds_and_names_the_sample_and_the_sign_in()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/"));

        // BR-001: nothing on the page may say Cutlist removes anything by itself.
        Assert.That(page.QuerySelector("meta[name='description']")!.GetAttribute("content"), Does.Not.Contain("removes").IgnoreCase);
        Assert.That(page.Body!.TextContent, Does.Not.Contain("removes").IgnoreCase);
        Assert.That(page.QuerySelector(".dim-title-local")?.TextContent, Does.Contain("The clips shown are NASA sample footage."));
        Expect.Each(page.QuerySelectorAll($"a[href='{SignIn}']").Where(a => a.TextContent.Contains("own video")), a => Assert.That(a.TextContent.Trim(), Is.EqualTo("Sign in to use your own video")));
        Assert.That(page.QuerySelector(".dim-cardfab")?.TextContent.Trim(), Is.EqualTo("Replay or share"));
        Assert.That(page.QuerySelector(".v2-theme")?.GetAttribute("role"), Is.EqualTo("toolbar"));
        // "How it works" is the reel's one escape; the hidden skip link that repeated it is gone.
        Assert.That(page.QuerySelector(".dim-jump"), Is.Null);
    }

    [Test]
    public async Task Landing_reel_keeps_how_it_works_and_the_sample_steps_without_a_scroll_hint()
    {
        using var app = new TestApp(environment: "Production");
        var page = await Page(await Anonymous(app).GetAsync("/"));

        var howItWorks = Expect.Single(page.QuerySelectorAll("a[href='#steps']"));
        Assert.That(Name(howItWorks), Does.Contain("How it works"));
        var stepLinks = page.QuerySelectorAll("#steps a").ToArray();
        foreach (var step in new[] { "Add video", "Review", "Your cut", "Download" })
            Assert.That(stepLinks.Any(link => Name(link).StartsWith(step, StringComparison.Ordinal)), Is.True,
                $"The landing page keeps the '{step}' sample step.");

        var scrollHint = page.QuerySelectorAll("body *")
            .Where(element => element.Children.Length == 0
                && element.TextContent.Trim().Equals("Scroll", StringComparison.OrdinalIgnoreCase))
            .Select(element => element.LocalName).ToArray();
        Assert.That(scrollHint, Is.Empty, "The reel must not show a standalone Scroll instruction.");
    }

    [Test]
    public async Task Landing_sample_links_open_the_loaded_video_before_review()
    {
        using var app = new TestApp(environment: "Production");
        using var client = Anonymous(app);
        using var landingResponse = await client.GetAsync("/");
        var landing = await Page(landingResponse);
        // BR-001/BR-004: the sample opens undecided, so no earlier choice is presented as made for you.
        var links = landing.QuerySelectorAll("a[href]")
            .Where(link => link.TextContent.Trim() is "Sample" or "Try the sample").ToArray();
        foreach (var label in new[] { "Sample", "Try the sample" })
            Assert.That(links.Any(link => link.TextContent.Trim() == label), Is.True, $"No '{label}' link on the landing page.");
        Expect.Each(links, link => Assert.That(link.GetAttribute("href"), Is.EqualTo("/demo?fresh=true")));

        // The href the page actually carries, not a guessed route.
        using var entryResponse = await client.GetAsync(links[0].GetAttribute("href"));
        var entry = await Page(entryResponse);
        Assert.That(entry.QuerySelector("[aria-current='step']")?.TextContent, Does.Contain("Add video"));
        Assert.That(entry.QuerySelector("main video")?.GetAttribute("src"), Is.EqualTo("/media/sample/sample.mp4"));
        Assert.That(entry.QuerySelector("input[type='file']"), Is.Null);

        var next = entry.QuerySelector("main a[href^='/demo/source']");
        Assert.That(next, Is.Not.Null);
        var nextHref = next.GetAttribute("href")!;
        Assert.That(nextHref, Does.Contain("d1=pending"));
        Assert.That(nextHref, Does.Contain("d2=pending"));
        Assert.That(entry.QuerySelector(".steps a[href^='/demo/source']"), Is.Not.Null);
        Assert.That(entry.QuerySelector($"main a[href='{SignIn}']"), Is.Not.Null);
        using var reviewResponse = await client.GetAsync(nextHref);
        var review = await Page(reviewResponse);
        Assert.That(review.QuerySelector("main h1")?.TextContent.Trim(), Is.EqualTo("Review suggestions"));
        var articles = review.QuerySelectorAll("article[data-detail]");
        Assert.That(articles, Has.Count.EqualTo(2));
        Expect.Each(articles, article => Assert.That(article.GetAttribute("data-value"), Is.EqualTo("pending")));
        Assert.That(review.QuerySelector(".steps a[href='/demo']")?.TextContent, Does.Contain("Add video"));
        // Only "Your cut" carries the hook the review script uses to open or close it; any other
        // step carrying it would be the one the script locks.
        var planStep = Expect.Single(review.QuerySelectorAll(".steps #plan-step"));
        Assert.That(planStep.TextContent, Does.Contain("Your cut"));
        Assert.That(review.QuerySelectorAll(".steps [data-plan-step]"), Is.Empty);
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

    // Every decided sample opens an unapproved draft whose planned runtime matches the choices made.
    [TestCase("d1=t1&d2=kept", "01:06.3")]
    [TestCase("d1=t1&d2=removed", "00:59.8")]
    [TestCase("d1=t2&d2=kept", "01:06.0")]
    [TestCase("d1=t2&d2=removed", "00:59.5")]
    [TestCase("d1=kept&d2=kept", "01:09.8")]
    [TestCase("d1=kept&d2=removed", "01:03.3")]
    public async Task Sample_plan_opens_an_unapproved_draft_with_the_decided_runtime(string choices, string runtime)
    {
        using var app = new TestApp(environment: "Development");
        var response = await Anonymous(app).GetAsync($"/demo/plan?{choices}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector(".plan-tag")!.TextContent.Trim(), Is.EqualTo("Not approved yet"));
        var nums = page.QuerySelector(".runtime")!;
        Assert.That(nums.TextContent, Does.Contain(runtime));
        Assert.That(nums.QuerySelectorAll("div > strong").Last().TextContent.Trim(), Is.EqualTo(runtime));
        Assert.That(page.QuerySelector("form[data-approve-form]"), Is.Not.Null);
        Assert.That(page.QuerySelector("[data-approve]")!.HasAttribute("disabled"), Is.False);
    }

    [Test]
    public async Task The_sample_download_offers_the_way_to_real_footage()
    {
        using var app = new TestApp(environment: "Production");
        var response = await Anonymous(app).GetAsync("/demo/export");

        var page = await Page(response);
        var wayIn = page.QuerySelector($".d5-exp-cta a[href='{SignIn}']");
        Assert.That(wayIn, Is.Not.Null);
        Assert.That(wayIn.TextContent, Does.Contain("Use my own video"));
        Assert.That(page.QuerySelector($"nav[aria-label='Main'] a[href='{SignIn}']"), Is.Not.Null);
    }

    [Test]
    public async Task Sample_approval_refuses_a_post_without_the_antiforgery_token()
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);

        var response = await client.PostAsync("/demo/plan", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["reviewed"] = "true" }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Sample_approval_redirects_to_the_approved_sample_plan()
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);
        const string choices = "d1=kept&d2=kept";
        var draft = await Page(await client.GetAsync($"/demo/plan?{choices}"));
        var form = draft.QuerySelector("form[data-approve-form]")!;
        Assert.That(form, Is.Not.Null);

        var response = await client.PostAsync(form.GetAttribute("action"), new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = form.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!,
                ["reviewed"] = "true",
            }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!.IsAbsoluteUri
            ? response.Headers.Location.PathAndQuery : response.Headers.Location.OriginalString;
        Assert.That(location, Does.StartWith("/demo/plan"));
        Assert.That(location, Does.Contain("state=approved"));

        var approved = await Page(await client.GetAsync(location));
        Assert.That(approved.QuerySelector(".plan-tag")!.TextContent.Trim(), Is.EqualTo("Approved"));
        Assert.That(approved.QuerySelector("a#make-video"), Is.Not.Null);
    }

    [Test]
    public async Task Landing_reel_json_lists_nine_served_clips_six_previews_and_their_sample_links()
    {
        using var app = new TestApp(environment: "Production");
        var client = Anonymous(app);
        var landing = await Page(await client.GetAsync("/"));

        var script = landing.QuerySelector("script[data-dim-data]");
        Assert.That(script, Is.Not.Null);
        using var json = JsonDocument.Parse(script!.TextContent);
        var clips = json.RootElement.GetProperty("clips").EnumerateArray().ToArray();
        Assert.That(clips, Has.Length.EqualTo(9));
        var files = clips.Select(clip => clip.GetProperty("file").GetString()!).ToArray();
        Assert.That(files[0], Is.EqualTo("/media/sample/clips/01-take-1"));
        Expect.Each(files, file => Assert.That(file, Does.StartWith("/media/sample/clips/")));
        Assert.That(files, Does.Contain("/media/sample/clips/06-take-2"));
        Assert.That(files, Does.Contain("/media/sample/clips/10-pause"));
        Assert.That(files.Contains("/media/sample/clips/05-pause"), Is.False);
        Assert.That(Expect.Single(clips, clip => clip.GetProperty("file").GetString() == "/media/sample/clips/06-take-2").GetProperty("kind").GetString(), Is.EqualTo("take"));
        Assert.That(Expect.Single(clips, clip => clip.GetProperty("file").GetString() == "/media/sample/clips/10-pause").GetProperty("kind").GetString(), Is.EqualTo("pause"));
        foreach (var file in files)
        {
            await HeadOk(client, $"{file}.mp4");
            await HeadOk(client, $"{file}.jpg");
        }

        var previews = json.RootElement.GetProperty("previews");
        var expected = new[]
        {
            (Key: "kept-kept", Length: "1:09.8", Saved: "0.0 s"),
            (Key: "kept-removed", Length: "1:03.3", Saved: "6.5 s"),
            (Key: "t1-kept", Length: "1:06.3", Saved: "3.5 s"),
            (Key: "t1-removed", Length: "0:59.8", Saved: "10.0 s"),
            (Key: "t2-kept", Length: "1:06.0", Saved: "3.8 s"),
            (Key: "t2-removed", Length: "0:59.5", Saved: "10.3 s"),
        };
        Assert.That(previews.EnumerateObject().Select(preview => preview.Name),
            Is.EquivalentTo(expected.Select(preview => preview.Key)));
        foreach (var (key, length, saved) in expected)
        {
            var preview = previews.GetProperty(key);
            Assert.That(preview.GetProperty("length").GetString(), Is.EqualTo(length), key);
            Assert.That(preview.GetProperty("saved").GetString(), Is.EqualTo(saved), key);
            await HeadOk(client, preview.GetProperty("src").GetString()!);
        }

        var links = landing.QuerySelectorAll("[data-sample-link]");
        Assert.That(links, Is.Not.Empty);
        Expect.Each(links, link => Assert.That(link.GetAttribute("href"), Is.EqualTo("/demo?fresh=true")));
        foreach (var selector in new[]
        {
            "nav[aria-label='Main'] [data-sample-link]",
            ".dim-title-cta [data-sample-link]",
            ".dim-result [data-sample-link]",
            "#steps [data-sample-link]",
            "[data-dim-card] [data-sample-link]",
            "footer [data-sample-link]",
        })
            Assert.That(landing.QuerySelector(selector), Is.Not.Null, selector);
    }

    [TestCase("d1=t1&d2=kept")]
    [TestCase("d1=t2&d2=removed")]
    public async Task Sample_approval_refuses_a_flagged_removal_without_acknowledgement(string choices)
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);
        var (url, token) = await DraftApproveForm(client, choices);

        var response = await client.PostAsync(url, ApprovalPayload(token, acknowledged: false));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.Body!.TextContent, Does.Contain("Keep or review remaining suggestions before approving."));
        Assert.That(page.QuerySelector(".plan-tag")!.TextContent.Trim(), Is.EqualTo("Not approved yet"));
        Assert.That(page.QuerySelector("a#make-video"), Is.Null);
    }

    [TestCase("d1=t1&d2=kept", "/media/sample/cuts/cut-d1t1-d2kept.mp4")]
    [TestCase("d1=t2&d2=removed", "/media/sample/cuts/cut-d1t2-d2removed.mp4")]
    public async Task Sample_approval_redirects_after_acknowledging_a_flagged_removal(string choices, string cut)
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);
        var (url, token) = await DraftApproveForm(client, choices);

        var response = await client.PostAsync(url, ApprovalPayload(token, acknowledged: true));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var location = response.Headers.Location!.IsAbsoluteUri
            ? response.Headers.Location.PathAndQuery : response.Headers.Location.OriginalString;
        Assert.That(location, Does.StartWith("/demo/plan"));
        Assert.That(location, Does.Contain(choices));
        Assert.That(location, Does.Contain("state=approved"));

        var approved = await Page(await client.GetAsync(location));
        Assert.That(approved.QuerySelector(".plan-tag")!.TextContent.Trim(), Is.EqualTo("Approved"));
        var makeVideo = approved.QuerySelector("a#make-video");
        Assert.That(makeVideo, Is.Not.Null);
        var exportHref = makeVideo!.GetAttribute("href")!;
        Assert.That(exportHref, Does.StartWith("/demo/export"));

        var exportResponse = await client.GetAsync(exportHref);
        Assert.That(exportResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var export = await Page(exportResponse);
        Assert.That(export.QuerySelector("video[data-player-video]")?.GetAttribute("src"), Is.EqualTo(cut));
    }

    // The review box and the acknowledgements count only from the posted form: the same names in the URL approve nothing.
    [Test]
    public async Task Sample_approval_reads_its_boxes_from_the_form_not_the_url()
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);
        var (url, token) = await DraftApproveForm(client, "d1=t2&d2=removed");

        var response = await client.PostAsync($"{url}&reviewed=true&acknowledged=1",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.Body!.TextContent, Does.Contain("Keep or review remaining suggestions before approving."));
        Assert.That(page.QuerySelector("a#make-video"), Is.Null);
    }

    // Only the plain field names count: "form."-prefixed boxes approve nothing.
    [Test]
    public async Task Sample_approval_ignores_prefixed_boxes()
    {
        // Arrange
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);
        var (url, token) = await DraftApproveForm(client, "d1=t2&d2=removed");

        // Act
        var response = await client.PostAsync(url, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["form.Reviewed"] = "true", ["form.Acknowledged"] = "1",
        }));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.Body!.TextContent, Does.Contain("Keep or review remaining suggestions before approving."));
        Assert.That(page.QuerySelector("a#make-video"), Is.Null);
    }

    [Test]
    public async Task Both_kept_sample_plan_and_export_leave_nothing_to_remove()
    {
        using var app = new TestApp(environment: "Development");
        var client = Anonymous(app);

        var planResponse = await client.GetAsync("/demo/plan?d1=kept&d2=kept");
        Assert.That(planResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var plan = await Page(planResponse);
        Assert.That(plan.Body!.TextContent, Does.Contain("The whole recording stays."));
        Assert.That(plan.Body!.TextContent, Does.Contain("Nothing is removed"));

        var exportResponse = await client.GetAsync("/demo/export?d1=kept&d2=kept&state=ready");
        Assert.That(exportResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var export = await Page(exportResponse);
        Assert.That(export.Body!.TextContent, Does.Contain("Nothing comes out"));
        Assert.That(export.QuerySelector("a[download]"), Is.Null);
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
