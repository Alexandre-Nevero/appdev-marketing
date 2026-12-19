using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using RoughCut.Web.Data;
using RoughCut.Web.Media;
using RoughCut.Web.Models;

namespace RoughCut.Web.Tests;

// The import form's Data Annotations (ImportViewModel) and the Projects page's form tag helpers, through the real app
// (F-001, ERR-001). A refused form is answered before the upload is read, so no media tools are configured here.
public sealed class ImportFormTests
{
    const string Email = "owner@example.com";
    const string Password = "Correct-horse-9";
    const string Summary = "Check the highlighted fields or time ranges.";   // ERR-001
    static readonly byte[] Recording = [0, 0, 0, 24, 102, 116, 121, 112];   // refused forms never read it; the 200-character test passes it on to the service

    readonly TestApp app = new();
    HttpClient client = null!;

    [SetUp]
    public async Task InitializeAsync()
    {
        await app.CreateOwnerAsync(Email, Password);
        client = await app.SignedInClientAsync(Email, Password);
    }

    [TearDown]
    public void DisposeApp()
    {
        client.Dispose();
        app.Dispose();
    }

    static async Task<IDocument> Page(HttpResponseMessage response) =>
        new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());

    // Posts the import form like a browser: the fields in page order, then the form's own hidden inputs (the
    // antiforgery token and the checkbox's "false"), to the form's own action.
    async Task<HttpResponseMessage> Import(string? title, bool consent, byte[]? recording)
    {
        var form = (await Page(await client.GetAsync("/Projects"))).QuerySelector("form.import-form")!;
        var content = new MultipartFormDataContent();
        if (recording is not null)
        {
            var file = new ByteArrayContent(recording);
            file.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
            content.Add(file, "Recording", "lesson.mp4");
        }
        if (title is not null) content.Add(new StringContent(title), "Title");
        if (consent) content.Add(new StringContent("true"), "Consent");
        foreach (var hidden in form.QuerySelectorAll("input[type=hidden]"))
            content.Add(new StringContent(hidden.GetAttribute("value")!), hidden.GetAttribute("name")!);
        return await client.PostAsync(form.GetAttribute("action"), content);
    }

    static int Occurrences(IDocument page, string text) => Regex.Matches(page.Body!.TextContent, Regex.Escape(text)).Count;

    static string? Invalid(IDocument page, string selector) => page.QuerySelector(selector)!.GetAttribute("aria-invalid");

    int ProjectCount()
    {
        var count = 0;
        app.WithDb(db => count = db.Projects.Count());
        return count;
    }

    [TestCase("")]
    [TestCase("   ")]
    public async Task A_missing_title_is_refused_on_the_title_field_and_nothing_is_imported(string title)
    {
        // Act
        var response = await Import(title, consent: true, Recording);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(Invalid(page, "input[name=Title]"), Is.EqualTo("true"));
        Assert.That(page.QuerySelector("#title-error")!.TextContent, Is.EqualTo("Enter a title."));
        Assert.That(Occurrences(page, "Enter a title."), Is.EqualTo(1));   // annotation and service never both report it
        Assert.That(Invalid(page, "input[name=Consent][type=checkbox]"), Is.Null);
        Assert.That(page.QuerySelector("input[name=Consent][type=checkbox]")!.HasAttribute("checked"), Is.True);
        Assert.That(Invalid(page, "input[name=Recording]"), Is.Null);
        Assert.That(page.QuerySelector("form.import-form [role=alert]")!.TextContent.Trim(), Is.EqualTo(Summary));
        Assert.That(ProjectCount(), Is.EqualTo(0));
    }

    [Test]
    public async Task Unchecked_consent_is_refused_on_the_consent_field_and_the_title_is_kept()
    {
        // Act
        var response = await Import("Lesson draft", consent: false, Recording);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        Assert.That(page.QuerySelector("input[name=Title]")!.GetAttribute("value"), Is.EqualTo("Lesson draft"));
        Assert.That(Invalid(page, "input[name=Title]"), Is.Null);
        var consent = page.QuerySelector("input[name=Consent][type=checkbox]")!;
        Assert.That(consent.GetAttribute("aria-invalid"), Is.EqualTo("true"));
        Assert.That(consent.HasAttribute("checked"), Is.False);
        Assert.That(page.QuerySelector("#consent-error")!.TextContent, Is.EqualTo("Confirm you have permission to process this recording."));
        Assert.That(Occurrences(page, "Confirm you have permission to process this recording."), Is.EqualTo(1));
        Assert.That(Occurrences(page, Summary), Is.EqualTo(1));
        Assert.That(ProjectCount(), Is.EqualTo(0));
    }

    [Test]
    public async Task A_title_over_200_characters_is_refused_and_kept_for_editing()
    {
        // Arrange
        var title = new string('a', 201);

        // Act
        var response = await Import(title, consent: true, Recording);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await Page(response);
        var input = page.QuerySelector("input[name=Title]")!;
        Assert.That(input.GetAttribute("aria-invalid"), Is.EqualTo("true"));
        Assert.That(input.GetAttribute("value"), Is.EqualTo(title));
        Assert.That(page.QuerySelector("input[name=Consent][type=checkbox]")!.HasAttribute("checked"), Is.True);
        Assert.That(page.QuerySelector("#title-error")!.TextContent, Is.EqualTo("Enter a title of 200 characters or fewer."));
        Assert.That(Occurrences(page, "Enter a title of 200 characters or fewer."), Is.EqualTo(1));
        Assert.That(Occurrences(page, Summary), Is.EqualTo(1));
        Assert.That(ProjectCount(), Is.EqualTo(0));
    }

    [Test]
    public async Task A_200_character_title_passes_the_form_and_reaches_the_import_service()
    {
        // Act
        var page = await Page(await Import(new string('a', 200), consent: true, Recording));

        // Assert
        Assert.That(Invalid(page, "input[name=Title]"), Is.Null);
        Assert.That(page.Body!.TextContent, Does.Not.Contain("200 characters or fewer"));
        // The service probes the file next; with no ffprobe configured it stops there (ERR-006), never on the title.
        Assert.That(page.Body.TextContent, Does.Contain("A local processing dependency is unavailable. Check setup."));
        Assert.That(ProjectCount(), Is.EqualTo(0));
    }

    [Test]
    public async Task An_empty_form_reports_each_field_once_with_one_summary()
    {
        // Act
        var page = await Page(await Import(title: null, consent: false, recording: null));

        // Assert
        Assert.That(Invalid(page, "input[name=Title]"), Is.EqualTo("true"));
        Assert.That(Invalid(page, "input[name=Consent][type=checkbox]"), Is.EqualTo("true"));
        Assert.That(Invalid(page, "input[name=Recording]"), Is.EqualTo("true"));
        Assert.That(Occurrences(page, "Enter a title."), Is.EqualTo(1));
        Assert.That(Occurrences(page, "Confirm you have permission to process this recording."), Is.EqualTo(1));
        Assert.That(Occurrences(page, "Choose an MP4 recording."), Is.EqualTo(1));
        Assert.That(Occurrences(page, Summary), Is.EqualTo(1));
        Assert.That(ProjectCount(), Is.EqualTo(0));
    }

    [Test]
    public async Task A_named_but_empty_file_is_no_recording()
    {
        // Act
        var page = await Page(await Import("Lesson 1", consent: true, recording: []));

        // Assert
        Assert.That(Invalid(page, "input[name=Recording]"), Is.EqualTo("true"));
        Assert.That(page.QuerySelector("#recording-error")!.TextContent, Is.EqualTo("Choose an MP4 recording."));
        Assert.That(page.QuerySelector("input[name=Title]")!.GetAttribute("value"), Is.EqualTo("Lesson 1"));
        Assert.That(page.QuerySelector("input[name=Consent][type=checkbox]")!.HasAttribute("checked"), Is.True);
        Assert.That(Occurrences(page, "Choose an MP4 recording."), Is.EqualTo(1));
        Assert.That(ProjectCount(), Is.EqualTo(0));
    }

    [Test]
    public void The_service_refuses_an_over_long_title_for_callers_without_the_form()
    {
        // Act
        var errors = ImportService.CheckForm(new string('a', 201), consent: true);

        // Assert
        Assert.That(errors, Is.EqualTo(new[] { new ImportError("Title", "Enter a title of 200 characters or fewer.") }));
        Assert.That(ImportService.CheckForm(new string('a', 200), consent: true), Is.Empty);
    }

    [Test]
    public async Task The_import_form_keeps_its_route_field_names_and_one_token()
    {
        var page = await Page(await client.GetAsync("/Projects"));

        var form = page.QuerySelector("form.import-form")!;
        Assert.That(form.GetAttribute("action"), Is.EqualTo("/Projects/Import"));
        Assert.That(form.GetAttribute("method"), Is.EqualTo("post"));
        Assert.That(form.GetAttribute("enctype"), Is.EqualTo("multipart/form-data"));
        Assert.That(form.HasAttribute("data-import-form"), Is.True);
        Assert.That(form.QuerySelectorAll("input[name=__RequestVerificationToken]"), Has.Length.EqualTo(1));
        // maxlength and data-val-* come from ImportViewModel's annotations, not from hand-written markup.
        Assert.That(form.QuerySelector("input#Title[name=Title][type=text][required][maxlength='200'][data-val-length-max='200'][data-val-required]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input#Consent[data-val-range-min=True]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input#Consent[name=Consent][type=checkbox][value=true][required]"), Is.Not.Null);
        Assert.That(form.QuerySelector("input#Recording[name=Recording][type=file][required]"), Is.Not.Null);
        Assert.That(form.QuerySelector("label[for=Title]"), Is.Not.Null);
        Assert.That(form.QuerySelector("label[for=Consent]"), Is.Not.Null);
        Assert.That(form.QuerySelector("label[for=Recording]"), Is.Not.Null);
        Assert.That(form.QuerySelector("[role=alert]"), Is.Null);   // no summary until something is refused
    }

    [Test]
    public async Task The_delete_form_posts_to_its_project_with_one_token_and_deletes_it()
    {
        // Arrange
        var project = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.Projects.Add(new Project { Id = project, OwnerId = db.Users.Single().Id, Title = "Lesson", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "lesson.mp4", Sha256 = new string('a', 64), DurationMs = 6000 });
            db.SaveChanges();
        });
        // Act
        var page = await Page(await client.GetAsync("/Projects"));

        // Assert
        var forms = page.QuerySelectorAll("form");
        Assert.That(forms.Select(f => f.QuerySelectorAll("input[name=__RequestVerificationToken]").Length), Is.All.EqualTo(1));
        var delete = page.QuerySelector("#project-list form.pc-delete")!;
        Assert.That(delete.GetAttribute("action"), Is.EqualTo($"/Projects/{project}/Delete"));
        Assert.That(delete.GetAttribute("method"), Is.EqualTo("post"));

        var token = delete.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        // Act
        var response = await client.PostAsync(delete.GetAttribute("action"), new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["confirm"] = "true" }));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/Projects"));
        Assert.That((await Page(await client.GetAsync("/Projects"))).QuerySelector("#project-list"), Is.Null);
    }
}
