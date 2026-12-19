using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Rendering;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// Verifies that the Tag Helper POST forms in the editor (Review/Source) and the final-cut page (Export/Index)
// emit byte-identical action URLs and exactly one antiforgery token per form across live,
// demo and preview routing contexts (including Guid.Empty). The cut plan is checked on the final-cut page, so
// /Projects/{id}/Plan, /demo/plan and /preview/plan only redirect there.
public sealed class FormTagHelperTests
{
    const string OwnerEmail = "owner@example.com";
    const string Password = "Correct-horse-9";
    const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    TestApp app = null!;
    HttpClient client = null!;
    string owner = "";
    Guid project;

    static TranscriptLine TimedLine(int index, long startMs, string text)
    {
        var words = text.Split(' ').Select((word, i) =>
        {
            var start = startMs + i * 400;
            return new TranscriptWord(word, start, start + 300, Math.Max(0, start - 50), start + 350);
        }).ToList();
        return new TranscriptLine
        {
            Index = index,
            StartMs = words[0].StartMs,
            EndMs = words[^1].EndMs,
            Available = true,
            RawText = text,
            Text = text,
            Words = WordTimes.Serialize(words),
        };
    }

    [SetUp]
    public async Task InitializeAsync()
    {
        app = new TestApp(
            services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))),
            environment: "Development");
        await app.CreateOwnerAsync(OwnerEmail, Password);
        project = Guid.NewGuid();
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Tag Helper Clip", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "clip.mp4", Sha256 = Sha, DurationMs = 20_000 });
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "ggml-base.bin", Language = "en", Timing = "approximate",
                Lines =
                [
                    TimedLine(0, 5_000, "we launched in three sorry we launched in four"),
                ],
            });
            db.SaveChanges();
        });
        client = await app.SignedInClientAsync(OwnerEmail, Password);
    }

    [TearDown]
    public Task DisposeAsync()
    {
        client.Dispose();
        app.Dispose();
        return Task.CompletedTask;
    }

    async Task<IDocument> LoadPageAsync(string path)
    {
        var response = await client.GetAsync(path);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }

    static void AssertEveryFormHasOneToken(IDocument page, string context)
    {
        var forms = page.QuerySelectorAll("form");
        Assert.That(forms, Is.Not.Empty, $"Expected at least one form in {context}.");
        foreach (var form in forms)
        {
            var action = form.GetAttribute("action");
            Assert.That(form.GetAttribute("method")?.ToLowerInvariant(), Is.EqualTo("post"), $"{context}: {action}");
            var tokens = form.QuerySelectorAll("input[name='__RequestVerificationToken']");
            Assert.That(tokens.Length, Is.EqualTo(1), $"{context}: form '{action}' should have exactly one antiforgery token.");
            Assert.That(tokens[0].GetAttribute("value"), Is.Not.Empty, $"{context}: form '{action}' token should be non-empty.");
        }
    }

    static string FormAction(IDocument page, string selector)
    {
        var form = page.QuerySelector(selector);
        Assert.That(form, Is.Not.Null, $"Missing form matching '{selector}'.");
        return form!.GetAttribute("action")!;
    }

    [Test]
    public async Task Source_review_before_analysis_renders_exact_form_actions_and_one_token_per_form()
    {
        var page = await LoadPageAsync($"/Projects/{project}/Review");

        AssertEveryFormHasOneToken(page, "Source before analysis");

        Assert.That(FormAction(page, "#possible-retakes form.ed-proposals-first"),
            Is.EqualTo($"/Projects/{project}/Source/Analyze"));
        Assert.That(FormAction(page, "ol.ed-transcript form"),
            Is.EqualTo($"/Projects/{project}/Source/Transcript/Correct"));
        Assert.That(FormAction(page, ".ed-history form:has([data-undo])"), Is.EqualTo($"/Projects/{project}/Plan/Undo"));
        Assert.That(FormAction(page, ".ed-history form:has([data-redo])"), Is.EqualTo($"/Projects/{project}/Plan/Redo"));
        Assert.That(FormAction(page, "form[data-cut-form]"), Is.EqualTo($"/Projects/{project}/Plan/Remove"));
        Assert.That(FormAction(page, "form[data-restore-form]"), Is.EqualTo($"/Projects/{project}/Plan/Restore"));

        var sourceToolForms = page.QuerySelectorAll("#source-tools form")
            .Select(f => f.GetAttribute("action")).ToList();
        Assert.That(sourceToolForms, Is.EqualTo(new[]
        {
            $"/Projects/{project}/Source/Analyze",
            $"/Projects/{project}/Source/Transcribe",
            $"/Projects/{project}/Source/Sections",
        }));
    }

    [Test]
    public async Task Source_review_with_candidates_sections_and_proposals_renders_all_form_actions_and_one_token_per_form()
    {
        var sectionId = Guid.NewGuid();
        var earlierTakeId = Guid.NewGuid();
        var laterTakeId = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.Sections.Add(new TakeSection
            {
                Id = sectionId,
                ProjectId = project,
                Takes =
                [
                    new ConfirmedTake { Id = earlierTakeId, SectionId = sectionId, Index = 0, StartMs = 500, EndMs = 1_500 },
                    new ConfirmedTake { Id = laterTakeId, SectionId = sectionId, Index = 1, StartMs = 2_000, EndMs = 3_000 },
                ],
            });
            db.AnalysisRuns.Add(new AnalysisRun
            {
                ProjectId = project,
                Number = 1,
                ThresholdDbfs = -40,
                MinimumMs = 1500,
                HandleMs = 300,
                TranscriptRevision = 1,
                Candidates =
                [
                    new Candidate
                    {
                        Id = Guid.NewGuid(),
                        ProjectId = project,
                        Kind = CandidateKind.Repeat,
                        EarlierTakeId = earlierTakeId,
                        LaterTakeId = laterTakeId,
                        EarlierStartMs = 500,
                        EarlierEndMs = 1_500,
                        LaterStartMs = 2_000,
                        LaterEndMs = 3_000,
                        EarlierText = "first take",
                        LaterText = "second take",
                        Similarity = 0.9,
                        Flags = ["Numbers differ: one, two"],
                    },
                    new Candidate
                    {
                        Id = Guid.NewGuid(),
                        ProjectId = project,
                        Kind = CandidateKind.Quiet,
                        MeasuredStartMs = 12_000,
                        MeasuredEndMs = 15_000,
                        ProposedStartMs = 12_300,
                        ProposedEndMs = 14_700,
                    },
                ],
            });
            db.SaveChanges();
        });

        var page = await LoadPageAsync($"/Projects/{project}/Review");

        AssertEveryFormHasOneToken(page, "Source with candidates, sections, and proposals");

        var repeatForm = page.QuerySelector("li[data-kind=repeat] form.ed-decide");
        Assert.That(repeatForm, Is.Not.Null);
        Assert.That(repeatForm!.GetAttribute("action"), Is.EqualTo($"/Projects/{project}/Plan/Decide"));
        Assert.That(repeatForm.GetAttribute("role"), Is.EqualTo("group"));
        Assert.That(repeatForm.GetAttribute("aria-label"), Is.EqualTo("Choose which take stays"));
        // asp-for keeps the posted names and gives each suggestion's fields an id of their own.
        Assert.That(repeatForm.QuerySelector("input[type=hidden][name=expectedRevision][data-val-required]"), Is.Not.Null);
        Assert.That(repeatForm.QuerySelector("input[type=checkbox][name=acknowledgeFlags][value=true]"), Is.Not.Null);
        Assert.That(repeatForm.QuerySelector("input[name=acknowledgeFlags][type=hidden]"), Is.Null);

        var quietForm = page.QuerySelector("li[data-kind=pause] form.ed-decide");
        Assert.That(quietForm, Is.Not.Null);
        Assert.That(quietForm!.GetAttribute("action"), Is.EqualTo($"/Projects/{project}/Plan/Decide"));
        Assert.That(quietForm.GetAttribute("role"), Is.EqualTo("group"));
        Assert.That(quietForm.GetAttribute("aria-label"), Is.EqualTo("Decide whether to cut this part"));
        var ids = page.QuerySelectorAll("form [id]").Select(e => e.Id).ToList();
        Assert.That(ids, Is.Unique);

        Assert.That(FormAction(page, ".ed-bulk form"),
            Is.EqualTo($"/Projects/{project}/Plan/KeepPending"));
        Assert.That(FormAction(page, "ol.ed-transcript form"),
            Is.EqualTo($"/Projects/{project}/Source/Transcript/Correct"));
        Assert.That(FormAction(page, "#possible-retakes form"),
            Is.EqualTo($"/Projects/{project}/Source/Proposals"));

        var sourceToolForms = page.QuerySelectorAll("#source-tools form")
            .Select(f => f.GetAttribute("action")).ToList();
        Assert.That(sourceToolForms, Is.EqualTo(new[]
        {
            $"/Projects/{project}/Source/Analyze",
            $"/Projects/{project}/Source/Transcribe",
            $"/Projects/{project}/Source/Sections/{sectionId}/Remove",
            $"/Projects/{project}/Source/Sections",
        }));
    }

    [Test]
    public async Task The_plan_address_redirects_to_the_final_cut_page()
    {
        // Act
        var response = await client.GetAsync($"/Projects/{project}/Plan");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo($"/Projects/{project}/Export"));
    }

    [Test]
    public async Task Export_page_renders_exact_render_cancel_and_retry_actions_with_one_token_per_form()
    {
        string digest;
        using (var scope = app.Services.CreateScope())
        {
            var plans = scope.ServiceProvider.GetRequiredService<PlanService>();
            var current = (await plans.CurrentAsync(owner, project))!;
            digest = current.Digest;
            var approved = await plans.ApproveAsync(owner, project, current.Revision, current.Digest, reviewed: true);
            Assert.That(approved.Error, Is.Null);
        }

        // Approved, no render job yet -> the Export form: it approves the cut shown and renders it at the chosen size.
        var ready = await LoadPageAsync($"/Projects/{project}/Export");
        AssertEveryFormHasOneToken(ready, "Export ready to render");
        var renderActions = ready.QuerySelectorAll("main form").Select(f => f.GetAttribute("action")).ToList();
        Assert.That(renderActions, Is.EqualTo(new[] { $"/Projects/{project}/Export/Start" }));
        var export = ready.QuerySelector("main form")!;
        Assert.That(export.QuerySelector("input[type=hidden][name=expectedRevision][data-val-required]"), Is.Not.Null);
        Assert.That(export.QuerySelector("input[type=hidden][name=digest]"), Is.Not.Null);
        Assert.That(export.QuerySelectorAll("input[type=radio][name=height]"), Is.Not.Empty);

        // Active render job -> Cancel render form.
        var activeJobId = Guid.NewGuid();
        app.WithDb(db =>
        {
            db.Jobs.Add(new JobRecord
            {
                Id = activeJobId,
                ProjectId = project,
                OwnerId = owner,
                Type = JobType.Render,
                RequestKey = ExportService.RequestKey(digest),
                State = JobState.Running,
                Stage = "Rendering kept ranges",
                ProcessedMs = 2_000,
            });
            db.SaveChanges();
        });

        var running = await LoadPageAsync($"/Projects/{project}/Export");
        AssertEveryFormHasOneToken(running, "Export running");
        var cancelActions = running.QuerySelectorAll("main form").Select(f => f.GetAttribute("action")).ToList();
        Assert.That(cancelActions, Is.EqualTo(new[] { $"/Projects/{project}/Jobs/{activeJobId}/Cancel" }));

        // Failed render job -> Retry render form.
        app.WithDb(db =>
        {
            var job = db.Jobs.Single(j => j.Id == activeJobId);
            job.State = JobState.Failed;
            job.FinishedAtUtc = DateTime.UtcNow;
            db.SaveChanges();
        });

        var failed = await LoadPageAsync($"/Projects/{project}/Export");
        AssertEveryFormHasOneToken(failed, "Export failed");
        var retryActions = failed.QuerySelectorAll("main form").Select(f => f.GetAttribute("action")).ToList();
        Assert.That(retryActions, Is.EqualTo(new[] { $"/Projects/{project}/Export/Start" }));
    }

    [TestCase("Demo", "/demo/source", "/demo/plan", "/demo/export")]
    [TestCase("Preview", "/preview/source", "/preview/plan", "/preview/export")]
    public async Task Demo_and_preview_contexts_post_nothing_to_projects_and_generate_exact_empty_guid_urls(
        string controller, string sourcePath, string planPath, string exportPath)
    {
        // First verify the real /demo/* and /preview/* endpoints keep their choices in the address and post nothing.
        var sourcePage = await LoadPageAsync(sourcePath);
        Assert.That(sourcePage.QuerySelectorAll("form[action^='/Projects']"), Is.Empty);

        var plan = await client.GetAsync($"{planPath}?d1=t2&d2=removed");
        Assert.That(plan.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(plan.Headers.Location?.OriginalString, Is.EqualTo($"{exportPath}?d1=t2&d2=removed"));

        var exportPage = await LoadPageAsync(exportPath);
        Assert.That(exportPage.QuerySelectorAll("form[action^='/Projects']"), Is.Empty);

        // Next render each view directly under the Demo/Preview controller route context with ProjectId = Guid.Empty
        // (and Sample unset so every Tag Helper form executes) to prove explicit asp-controller produces exact
        // /Projects/00000000-0000-0000-0000-000000000000/... URLs without relying on ambient controller values.
        const string emptyId = "00000000-0000-0000-0000-000000000000";
        var sectionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var jobId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        var reviewModel = new ReviewScreen
        {
            Title = "Empty Guid Check",
            Plan = 1,
            SourceMs = 20_000,
            Approval = ApprovalState.Draft,
            ProjectId = Guid.Empty,
            ApprovalId = Guid.Empty,
            TranscriptRevision = 1,
            Transcript = TranscriptState.Ready,
            Sections = [new("Section 1", new(500, 3_000), sectionId)],
            Suggestions =
            [
                new(1, SuggestionKind.RepeatedTake, new(500, 3_000), Decision.Pending, "Repeat")
                {
                    CandidateId = Guid.NewGuid(),
                    Takes = [new(1, new(500, 1_500), "one"), new(2, new(2_000, 3_000), "two")],
                },
                new(2, SuggestionKind.QuietSection, new(12_000, 15_000), Decision.Pending, "Quiet")
                {
                    CandidateId = Guid.NewGuid(),
                },
            ],
            Segments = [new(new(0, 1_000), "hello", LineIndex: 0)],
            ManualRemoved = [new(4_000, 5_000)],
            Proposals = [new("5000-6000|7000-8000", [new(1, new(5_000, 6_000), "a"), new(2, new(7_000, 8_000), "b")])],
            ProposalRevision = 1,
            ProposalsConfirmable = false,
            SourceHref = sourcePath,
            PlanHref = planPath,
            ExportHref = exportPath,
        };

        var renderedSourceBefore = await RenderViewAsync("~/Views/Review/Source.cshtml", reviewModel, controller, "Source", sourcePath);
        AssertEveryFormHasOneToken(renderedSourceBefore, $"{controller} Source (unconfirmable) Guid.Empty");
        Assert.That(renderedSourceBefore.QuerySelectorAll("form").Select(f => f.GetAttribute("action")).ToList(), Is.EqualTo(new[]
        {
            $"/Projects/{emptyId}/Plan/Undo",
            $"/Projects/{emptyId}/Plan/Redo",
            $"/Projects/{emptyId}/Source/Analyze",
            $"/Projects/{emptyId}/Source/Transcribe",
            $"/Projects/{emptyId}/Source/Sections/{sectionId}/Remove",
            $"/Projects/{emptyId}/Source/Sections",
            $"/Projects/{emptyId}/Plan/Decide",
            $"/Projects/{emptyId}/Plan/Decide",
            $"/Projects/{emptyId}/Plan/KeepPending",
            $"/Projects/{emptyId}/Source/Analyze",
            $"/Projects/{emptyId}/Source/Transcript/Correct",
            $"/Projects/{emptyId}/Plan/Remove",
            $"/Projects/{emptyId}/Plan/Restore",
        }));

        var renderedSourceConfirmable = await RenderViewAsync("~/Views/Review/Source.cshtml",
            reviewModel with { ProposalsConfirmable = true }, controller, "Source", sourcePath);
        AssertEveryFormHasOneToken(renderedSourceConfirmable, $"{controller} Source (confirmable) Guid.Empty");
        Assert.That(FormAction(renderedSourceConfirmable, "#possible-retakes form"),
            Is.EqualTo($"/Projects/{emptyId}/Source/Proposals"));

        var approvedPlan = reviewModel with { Approval = ApprovalState.Approved, Suggestions = [] };
        var renderedExportReady = await RenderViewAsync("~/Views/Export/Index.cshtml",
            new ExportScreen { Plan = approvedPlan, Render = JobState.Queued, ProjectId = Guid.Empty, ApprovalId = Guid.Empty },
            controller, "Export", exportPath);
        AssertEveryFormHasOneToken(renderedExportReady, $"{controller} Export ready Guid.Empty");
        Assert.That(renderedExportReady.QuerySelectorAll("form").Select(f => f.GetAttribute("action")).ToList(), Is.EqualTo(new[]
        {
            $"/Projects/{emptyId}/Export/Start",
        }));

        var renderedExportRunning = await RenderViewAsync("~/Views/Export/Index.cshtml",
            new ExportScreen { Plan = approvedPlan, Render = JobState.Running, ProjectId = Guid.Empty, ApprovalId = Guid.Empty, ActiveJobId = jobId, Started = true },
            controller, "Export", exportPath);
        AssertEveryFormHasOneToken(renderedExportRunning, $"{controller} Export running Guid.Empty");
        Assert.That(renderedExportRunning.QuerySelectorAll("form").Select(f => f.GetAttribute("action")).ToList(), Is.EqualTo(new[]
        {
            $"/Projects/{emptyId}/Jobs/{jobId}/Cancel",
        }));

        var renderedExportFailed = await RenderViewAsync("~/Views/Export/Index.cshtml",
            new ExportScreen { Plan = approvedPlan, Render = JobState.Failed, ProjectId = Guid.Empty, ApprovalId = Guid.Empty, Started = true },
            controller, "Export", exportPath);
        AssertEveryFormHasOneToken(renderedExportFailed, $"{controller} Export failed Guid.Empty");
        Assert.That(renderedExportFailed.QuerySelectorAll("form").Select(f => f.GetAttribute("action")).ToList(), Is.EqualTo(new[]
        {
            $"/Projects/{emptyId}/Export/Start",
        }));
    }

    async Task<IDocument> RenderViewAsync(string viewPath, object model, string controller, string action, string requestPath)
    {
        using var scope = app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var httpContext = new DefaultHttpContext { RequestServices = sp };
        httpContext.Request.Path = requestPath;
        var trimmed = requestPath.TrimStart('/');
        var endpoint = sp.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .First(e => string.Equals(e.RoutePattern.RawText?.TrimStart('/'), trimmed, StringComparison.OrdinalIgnoreCase));
        httpContext.SetEndpoint(endpoint);
        httpContext.Request.RouteValues["controller"] = controller;
        httpContext.Request.RouteValues["action"] = action;
        var routeData = new RouteData(httpContext.Request.RouteValues);
        var actionContext = new ActionContext(httpContext, routeData, new ActionDescriptor());

        var viewEngine = sp.GetRequiredService<IRazorViewEngine>();
        var viewResult = viewEngine.GetView(executingFilePath: null, viewPath: viewPath, isMainPage: false);
        Assert.That(viewResult.Success, Is.True, $"Could not find view {viewPath}.");

        var viewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary())
        {
            Model = model,
        };
        var tempData = new TempDataDictionary(httpContext, sp.GetRequiredService<ITempDataProvider>());
        await using var writer = new StringWriter();
        var viewContext = new ViewContext(actionContext, viewResult.View!, viewData, tempData, writer, new HtmlHelperOptions());
        await viewResult.View!.RenderAsync(viewContext);
        return new HtmlParser().ParseDocument(writer.ToString());
    }
}
