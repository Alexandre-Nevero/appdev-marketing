using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoughCut.Web.Analysis;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;
using RoughCut.Web.Plans;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// Step 4 (F-003): transcript-proposed retakes on the live Review Source screen, one-click confirmation into the
// latest current analysis run, word-precision take text, Edit before confirming, and FromProposal persistence.
public sealed class ProposalConfirmationTests
{
    const string OwnerEmail = "owner@example.com";
    const string OtherEmail = "other@example.com";
    const string Password = "Correct-horse-9";
    const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    const string Changed = "This project changed. Review the current version.";
    const string NotYours = "Sign in or open a project you own.";

    static readonly Guid QuietId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    // Words 400 ms apart, 300 ms long, with cuts in the middle of each 100 ms gap.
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

    // ---- unit tests: word-precision take text and FromProposal similarity gate ----

    [Test]
    public void Take_text_reads_words_mid_line_when_word_times_exist_and_falls_back_to_whole_lines_otherwise()
    {
        var timed = TimedLine(0, 1_000, "intro we launched in sorry we launched in March outro");
        var corrected = new TranscriptLine
        {
            Index = 1, StartMs = 8_000, EndMs = 9_500, Available = true, Edited = true,
            RawText = "old", Text = "edited whole line", Words = null,
        };

        // Words 1..4 are "we launched in sorry" (cuts 1350..2950); words 5..8 are "we launched in March" (cuts 2950..4550).
        Assert.That(Repeats.TakeText([timed, corrected], 1_350, 2_950), Is.EqualTo("we launched in sorry"));
        Assert.That(Repeats.TakeText([timed, corrected], 2_950, 4_550), Is.EqualTo("we launched in March"));
        // Without word times, a line counts only when wholly inside the take range.
        Assert.That(Repeats.TakeText([timed, corrected], 8_000, 9_500), Is.EqualTo("edited whole line"));
        Assert.That(Repeats.TakeText([timed, corrected], 8_200, 9_500), Is.EqualTo(""));
    }

    [Test]
    public void Proposal_confirmed_sections_bypass_the_manual_similarity_gate_and_keep_flags()
    {
        var lines = new[] { TimedLine(0, 1_000, "we need three steps sorry we need four steps now") };
        // Take 1: "we need three steps sorry" (950..2950); Take 2: "we need four steps now" (2950..4950).
        // Lexical similarity is 3/5 = 0.60 (below manual 0.85 threshold), and numbers differ (three vs four).
        TakeSection Make(bool fromProposal) => new()
        {
            ProjectId = Guid.NewGuid(),
            FromProposal = fromProposal,
            Takes =
            [
                new ConfirmedTake { Index = 0, StartMs = 950, EndMs = 2_950 },
                new ConfirmedTake { Index = 1, StartMs = 2_950, EndMs = 4_950 },
            ],
        };

        Assert.That(Repeats.ForSection(Guid.NewGuid(), Make(fromProposal: false), lines), Is.Empty);

        var candidate = Expect.Single(Repeats.ForSection(Guid.NewGuid(), Make(fromProposal: true), lines));
        Assert.That(candidate.EarlierText, Is.EqualTo("we need three steps sorry"));
        Assert.That(candidate.LaterText, Is.EqualTo("we need four steps now"));
        Assert.That(candidate.Similarity, Is.LessThan(Lexical.Threshold));
        Assert.That(candidate.Flags, Does.Contain("Numbers differ: three, four"));
    }

    // ---- service and live HTTP integration tests ----

    TestApp app = null!;
    HttpClient client = null!;
    string owner = "";
    Guid project;

    [SetUp]
    public async Task InitializeAsync()
    {
        app = new TestApp(services => services.Remove(services.Single(d => d.ImplementationType == typeof(JobWorker))));
        await app.CreateOwnerAsync(OwnerEmail, Password);
        project = Guid.NewGuid();
        app.WithDb(db =>
        {
            owner = db.Users.Single().Id;
            db.Users.Add(new IdentityUser { Id = "someone-else", UserName = "other-id", NormalizedUserName = "OTHER-ID" });
            db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Artemis clip", State = SourceState.Ready });
            db.Sources.Add(new Source { ProjectId = project, DisplayName = "artemis.mp4", Sha256 = Sha, DurationMs = 20_000 });
            db.TranscriptRevisions.Add(new TranscriptRevision
            {
                ProjectId = project, Number = 1, Tool = "whisper.cpp", Model = "ggml-base.bin", Language = "en", Timing = "approximate",
                Lines =
                [
                    // Restart inside one line: "we need three steps sorry" vs "we need four steps now" (similarity 0.60 < 0.85,
                    // wait: restart requires >= 2 identical words before the fumble -> "we need" repeats with 1 word between).
                    // Use "we launched three rockets sorry we launched four rockets" -> "we launched" restarts after 2 words? No, 2-word run allows <= 1 word between.
                    // Use "we launched in three sorry we launched in four" -> 3-word match "we launched in" with 2 words between ("three sorry") -> restart!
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

    async Task<T> Use<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = app.Services.CreateScope();
        return await work(scope.ServiceProvider);
    }

    void SeedAnalysisRun(int? transcriptRevision, int number = 1, bool withQuiet = true)
    {
        app.WithDb(db =>
        {
            var run = new AnalysisRun
            {
                ProjectId = project, Number = number, ThresholdDbfs = -40, MinimumMs = 1500, HandleMs = 300,
                TranscriptRevision = transcriptRevision,
            };
            if (withQuiet)
                run.Candidates.Add(new Candidate
                {
                    Id = QuietId, ProjectId = project, Kind = CandidateKind.Quiet,
                    MeasuredStartMs = 1_000, MeasuredEndMs = 3_500, ProposedStartMs = 1_300, ProposedEndMs = 3_200,
                });
            db.AnalysisRuns.Add(run);
            db.SaveChanges();
        });
    }

    async Task<IDocument> LoadPageAsync(string path)
    {
        var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }

    [Test]
    public async Task Proposals_cannot_be_confirmed_before_analysis_or_with_a_stale_analysis_run()
    {
        // No analysis run yet.
        var before = await Use(s => s.GetRequiredService<SectionService>().ProposalsAsync(owner, project));
        var proposal = Expect.Single(before.Proposals);
        Assert.That(before.TranscriptRevision, Is.EqualTo(1));
        Assert.That(before.Confirmable, Is.False);

        var refusedNoRun = await Use(s => s.GetRequiredService<SectionService>()
            .ConfirmProposalAsync(owner, project, 1, proposal.Key));
        Assert.That(refusedNoRun.Error, Is.EqualTo(Changed));

        // Analysis run that had no transcript (stale for transcript revision 1).
        SeedAnalysisRun(transcriptRevision: null);
        var stale = await Use(s => s.GetRequiredService<SectionService>().ProposalsAsync(owner, project));
        Assert.That(stale.Confirmable, Is.False);

        var refusedStale = await Use(s => s.GetRequiredService<SectionService>()
            .ConfirmProposalAsync(owner, project, 1, proposal.Key));
        Assert.That(refusedStale.Error, Is.EqualTo(Changed));
        Assert.That(await Use(s => s.GetRequiredService<SectionService>().ListAsync(owner, project)), Is.Empty);
    }

    [Test]
    public async Task Confirming_a_proposal_saves_the_section_and_pending_repeat_in_the_current_run_and_revokes_approval()
    {
        SeedAnalysisRun(transcriptRevision: 1);
        // Decide the quiet candidate and approve the plan first so we verify both are handled right.
        var decide = await Use(s => s.GetRequiredService<PlanService>()
            .DecideAsync(owner, project, 0, QuietId, DecisionChoice.Remove, false));
        Assert.That(decide.Error, Is.Null);
        var approve = await Use(s => s.GetRequiredService<PlanService>()
            .ApproveAsync(owner, project, decide.Plan!.Revision, decide.Plan.Digest, reviewed: true));
        Assert.That(approve.Error, Is.Null);

        var list = await Use(s => s.GetRequiredService<SectionService>().ProposalsAsync(owner, project));
        Assert.That(list.Confirmable, Is.True);
        var proposal = Expect.Single(list.Proposals);

        var confirmed = await Use(s => s.GetRequiredService<SectionService>()
            .ConfirmProposalAsync(owner, project, 1, proposal.Key));

        Assert.That(confirmed.Error, Is.Null);
        Assert.That(confirmed.SectionId, Is.Not.Null);

        var section = Expect.Single(await Use(s => s.GetRequiredService<SectionService>().ListAsync(owner, project)));
        Assert.That(section.FromProposal, Is.True);
        Assert.That(section.Takes.Count, Is.EqualTo(2));

        // No new analysis run was created; the repeat candidate joined run 1 alongside the quiet candidate.
        app.WithDb(db =>
        {
            var run = Expect.Single(db.AnalysisRuns.Include(r => r.Candidates).Where(r => r.ProjectId == project));
            Assert.That(run.Number, Is.EqualTo(1));
            Assert.That(run.Candidates.Count, Is.EqualTo(2));
        });

        var plan = (await Use(s => s.GetRequiredService<PlanService>().CurrentAsync(owner, project)))!;
        Assert.That(plan.Approval, Is.EqualTo(ApprovalState.Revoked));
        // Existing quiet decision stayed intact; new repeat arrived pending (BR-001) with its number flag (BR-002).
        var quiet = plan.Candidates.Single(c => c.Kind == CandidateKind.Quiet);
        Assert.That(quiet.Decision, Is.EqualTo(DecisionChoice.Remove));
        var repeat = plan.Candidates.Single(c => c.Kind == CandidateKind.Repeat);
        Assert.That(repeat.Decision, Is.Null);
        Assert.That(repeat.EarlierText, Is.EqualTo("we launched in three sorry"));
        Assert.That(repeat.LaterText, Is.EqualTo("we launched in four"));
        Assert.That(repeat.Flags, Does.Contain("Numbers differ: three, four"));
        // Confirmed takes disappear from the proposal list.
        var after = await Use(s => s.GetRequiredService<SectionService>().ProposalsAsync(owner, project));
        Assert.That(after.Proposals, Is.Empty);

        // Removing the section supersedes its repeat candidate and lets the proposal appear again.
        Assert.That(await Use(s => s.GetRequiredService<SectionService>().RemoveAsync(owner, project, section.Id)), Is.Null);
        var afterRemove = (await Use(s => s.GetRequiredService<PlanService>().CurrentAsync(owner, project)))!;
        Assert.That(afterRemove.Candidates.Select(c => c.Id), Is.EqualTo([QuietId]));
        Assert.That((await Use(s => s.GetRequiredService<SectionService>().ProposalsAsync(owner, project))).Proposals, Has.Exactly(1).Items);
    }

    [Test]
    public async Task Stale_transcript_revision_unknown_key_and_another_owner_are_refused()
    {
        SeedAnalysisRun(transcriptRevision: 1);
        var proposal = Expect.Single((await Use(s => s.GetRequiredService<SectionService>().ProposalsAsync(owner, project))).Proposals);

        Assert.That((await Use(s => s.GetRequiredService<SectionService>()
            .ConfirmProposalAsync(owner, project, 99, proposal.Key))).Error, Is.EqualTo(Changed));
        Assert.That((await Use(s => s.GetRequiredService<SectionService>()
            .ConfirmProposalAsync(owner, project, 1, "100-200|300-400"))).Error, Is.EqualTo(Changed));
        Assert.That((await Use(s => s.GetRequiredService<SectionService>()
            .ProposalsAsync("someone-else", project))).Proposals, Is.Empty);
        Assert.That((await Use(s => s.GetRequiredService<SectionService>()
            .ConfirmProposalAsync("someone-else", project, 1, proposal.Key))).Error, Is.EqualTo(NotYours));
    }

    [Test]
    public async Task Re_running_analysis_keeps_candidates_from_a_proposal_confirmed_section()
    {
        SeedAnalysisRun(transcriptRevision: 1, withQuiet: false);
        var proposal = Expect.Single((await Use(s => s.GetRequiredService<SectionService>().ProposalsAsync(owner, project))).Proposals);
        Assert.That((await Use(s => s.GetRequiredService<SectionService>()
            .ConfirmProposalAsync(owner, project, 1, proposal.Key))).Error, Is.Null);

        // Run AnalysisHandler directly (no FFmpeg configured, so quiet detector records a note and take comparison runs).
        var submitted = await Use(s => s.GetRequiredService<AnalysisService>().RequestAsync(owner, project, DetectorSettings.Default));
        Assert.That(submitted.Error, Is.Null);
        var handler = app.Services.GetServices<IJobHandler>().OfType<AnalysisHandler>().Single();
        var outcome = await handler.RunAsync(new JobRun(submitted.Job!.Id, project, 1, new CappedLog(), (_, _) => Task.CompletedTask),
            CancellationToken.None);
        Assert.That(outcome.Succeeded, Is.True);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await outcome.Publish!(db);
            await db.SaveChangesAsync();
        }

        var plan = (await Use(s => s.GetRequiredService<PlanService>().CurrentAsync(owner, project)))!;
        var repeat = Expect.Single(plan.Candidates, c => c.Kind == CandidateKind.Repeat);
        Assert.That(repeat.EarlierText, Is.EqualTo("we launched in three sorry"));
        Assert.That(repeat.LaterText, Is.EqualTo("we launched in four"));
        Assert.That(repeat.Similarity, Is.LessThan(Lexical.Threshold));
    }

    [Test]
    public async Task Live_review_page_shows_find_suggestions_first_before_analysis_and_confirms_after()
    {
        // Before any analysis run: drawer lists the proposal, says Find suggestions first, hides Confirm.
        var before = await LoadPageAsync($"/Projects/{project}/Review");
        var drawer = before.QuerySelector("#possible-retakes");
        Assert.That(drawer, Is.Not.Null);
        Assert.That(drawer!.TextContent, Does.Contain("Find suggestions first."));
        Assert.That(drawer.QuerySelector("form[action$='/Source/Proposals']"), Is.Null);
        Assert.That(drawer.QuerySelectorAll("button[data-proposal-play]").Length, Is.EqualTo(2));
        Assert.That(drawer.QuerySelector("a[href*='?edit=']"), Is.Not.Null);
        Assert.That(drawer.QuerySelector("summary")!.TextContent, Does.Contain("Possible retakes"));

        // Once a current analysis run exists (with an earlier quiet suggestion at 1300 ms): Confirm appears.
        SeedAnalysisRun(transcriptRevision: 1, withQuiet: true);
        var ready = await LoadPageAsync($"/Projects/{project}/Review");
        var form = ready.QuerySelector("#possible-retakes form[action$='/Source/Proposals']")!;
        Assert.That(form, Is.Not.Null);
        Assert.That(ready.QuerySelector("#possible-retakes")!.TextContent, Does.Not.Contain("Find suggestions first."));

        var key = form.QuerySelector("input[name=key]")!.GetAttribute("value")!;
        var revision = form.QuerySelector("input[name=transcriptRevision]")!.GetAttribute("value")!;
        var token = form.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        var post = await client.PostAsync($"/Projects/{project}/Source/Proposals",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["transcriptRevision"] = revision,
                ["key"] = key,
            }));

        Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var firstStart = RetakeProposer.Ranges(key)![0].StartMs;
        Assert.That(post.Headers.Location?.OriginalString, Is.EqualTo($"/Projects/{project}/Review?at={firstStart}"));

        // Following the redirect lands on the newly confirmed repeat card, not the earlier quiet card.
        var landed = await LoadPageAsync(post.Headers.Location!.OriginalString);
        var activeCard = Expect.Single(landed.QuerySelectorAll("article[data-detail]:not([hidden])"));
        Assert.That(activeCard.GetAttribute("data-start"), Is.EqualTo(firstStart.ToString()));
        Assert.That(activeCard.TextContent, Does.Contain("we launched in three sorry"));
        Assert.That(activeCard.TextContent, Does.Contain("we launched in four"));
        Assert.That(activeCard.TextContent, Does.Contain("Numbers differ: three, four"));
        Assert.That(landed.QuerySelector("#possible-retakes"), Is.Null, "no unconfirmed proposals left");
    }

    [Test]
    public async Task Edit_before_confirming_opens_source_tools_with_proposed_ranges_and_confirms_as_manual()
    {
        var review = await LoadPageAsync($"/Projects/{project}/Review");
        var editHref = review.QuerySelector("#possible-retakes a[href*='?edit=']")!.GetAttribute("href")!;
        var editPath = editHref.Split('#')[0];

        var editing = await LoadPageAsync(editPath);
        var sourceTools = editing.QuerySelector("#source-tools")!;
        Assert.That(sourceTools.HasAttribute("open"), Is.True);
        Assert.That(sourceTools.TextContent, Does.Contain("These are the proposed takes."));
        var starts = sourceTools.QuerySelectorAll("form[action$='/Source/Sections'] input[name=startMs]")
            .Select(i => i.GetAttribute("value")).ToList();
        var ends = sourceTools.QuerySelectorAll("form[action$='/Source/Sections'] input[name=endMs]")
            .Select(i => i.GetAttribute("value")).ToList();
        Assert.That(starts, Is.EqualTo(["4950", "6950"]));
        Assert.That(ends, Is.EqualTo(["6950", "8550"]));

        // Confirming through the manual form creates a regular (non-FromProposal) section.
        var form = sourceTools.QuerySelector("form[action$='/Source/Sections']")!;
        var token = form.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;
        var post = await client.PostAsync($"/Projects/{project}/Source/Sections", new FormUrlEncodedContent(
        [
            new("__RequestVerificationToken", token),
            new("startMs", "4950"), new("endMs", "6950"),
            new("startMs", "6950"), new("endMs", "8600"),
        ]));
        Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var section = Expect.Single(await Use(s => s.GetRequiredService<SectionService>().ListAsync(owner, project)));
        Assert.That(section.FromProposal, Is.False);
        Assert.That(section.Takes[1].Range.EndMs, Is.EqualTo(8600));

        // An unknown edit key leaves Source tools closed and empty.
        var unknown = await LoadPageAsync($"/Projects/{project}/Review?edit=100-200|300-400");
        Assert.That(unknown.QuerySelector("#source-tools")!.HasAttribute("open"), Is.False);
    }

    [Test]
    public async Task Another_owner_posting_a_proposal_confirmation_gets_not_found()
    {
        SeedAnalysisRun(transcriptRevision: 1);
        using (var scope = app.Services.CreateScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>()
                .CreateAsync(new IdentityUser { UserName = OtherEmail, Email = OtherEmail }, Password);
            Assert.That(created.Succeeded, Is.True);
        }
        using var other = await app.SignedInClientAsync(OtherEmail, Password);
        var otherPage = new HtmlParser().ParseDocument(await other.GetStringAsync("/Projects"));
        var token = otherPage.QuerySelector("input[name=__RequestVerificationToken]")!.GetAttribute("value")!;

        var response = await other.PostAsync($"/Projects/{project}/Source/Proposals",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["transcriptRevision"] = "1",
                ["key"] = "4950-6950|6950-8550",
            }));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
