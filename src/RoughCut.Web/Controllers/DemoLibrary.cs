using System.Text.Json;
using System.Text.Json.Serialization;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// What Cutlist's own pipeline produced for one demo recording (DemoLibraryBuild in the tests: import, normalize,
// whisper.cpp, confirm the transcript's take proposals, analyse). Nothing in demo.json is written by hand.
public sealed record DemoTake(int Number, int StartMs, int EndMs, string? Words);

public sealed record DemoSuggestion(SuggestionKind Kind, int StartMs, int EndMs, string Reason, string? Flag,
    IReadOnlyList<DemoTake> Takes);

public sealed record DemoLine(int? StartMs, int? EndMs, string Text, bool Uncertain);

public sealed record DemoSection(string Name, int StartMs, int EndMs);

public sealed record DemoAnalysis(string Transcriber, string? TranscriberVersion, string Model, string ModelSha256,
    double ThresholdDbfs, long MinimumMs, long HandleMs, IReadOnlyList<string> Notes, DateTime BuiltAtUtc);

public sealed record DemoRecording(int SourceMs, int Width, int Height, IReadOnlyList<DemoLine> Transcript,
    IReadOnlyList<DemoSection> Sections, IReadOnlyList<DemoSuggestion> Suggestions, DemoAnalysis Analysis);

// One demo project: a real public recording in wwwroot/media/demos/{Slug}/ (see the README there for source,
// window, encode and licence). Scenario is the kind of video it stands for on the landing page.
public sealed record DemoProject(string Slug, string Scenario, string Title, string Summary, string Speaker,
    string Credit, string CreditUrl)
{
    public string Folder => $"/media/demos/{Slug}";
    public string VideoUrl => $"{Folder}/{Slug}.mp4";
    public string PosterUrl => $"{Folder}/poster.jpg";
    public string PeaksUrl => $"{Folder}/peaks.json";
    public string Href => $"/demo/{Slug}";
}

// One suggestion drawn on a landing card: "repeat" (each take), "pause" or "extra", in source milliseconds.
public sealed record DemoMark(string Kind, int StartMs, int EndMs);

// A landing card: the sample or a demo project, with what Cutlist found in it.
public sealed record DemoCard(string Scenario, string Title, string Summary, string Speaker, string Href,
    string PosterUrl, string VideoUrl, int SourceMs, int Repeats, int Pauses, int Extras, IReadOnlyList<DemoMark> Marks,
    string Credit)
{
    // What could come out if every suggestion were cut, as the editor sums it ("Could save up to").
    public int SavableMs { get; init; }
    // The first line said twice, as the transcript has it; null when nothing was said twice.
    public string? RepeatedLine { get; init; }
}

// The public demo projects. Each opens in the real editor at /demo/{slug} with its decisions in the address, like the
// sample at /demo; nothing is saved, processed or rendered for a visitor.
public sealed class DemoLibrary(IWebHostEnvironment environment)
{
    public static readonly IReadOnlyList<DemoProject> Projects =
    [
        new("podcast", "Podcast recording", "Podcast: a conversation from orbit",
            "A podcast host talks with an astronaut on the space station. Cutlist marks three phrases that come back and the gaps between question and answer.",
            "NASA astronaut Jonny Kim, on the space station",
            "NASA, Simon Sinek podcast downlink, 17 July 2025", "https://images.nasa.gov/details/iss073m261981303_NASA_Astronaut_Discusses_Life_In_Space_With_Simon_Sinek_Podcast__250717"),
        new("lesson", "Educational lesson", "Lesson: a university class asks space",
            "A Purdue student asks an astronaut about launch day. Cutlist flags the silence before she answers and a phrase she says twice.",
            "NASA astronaut Loral O’Hara and a Purdue class",
            "NASA, Purdue University downlink, 3 January 2024", "https://images.nasa.gov/details/iss070m260031613_Expedition_70_Astronaut_Loral_O’Hara_Talks_with_Purdue_University_Students_240103"),
        new("product", "Product walkthrough", "Product: a new spacesuit, presented live",
            "Two presenters show NASA’s new xEMU suit on stage. Cutlist flags two lines said twice, and warns that the numbers in one pair differ.",
            "Amy Ross and Jim Bridenstine, NASA Headquarters",
            "NASA, Introducing Artemis Generation Spacesuits, 15 October 2019", "https://images.nasa.gov/details/NHQ_2019_1015_Introducing Artemis Generation Spacesuits"),
    ];

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = true,
    };

    readonly Dictionary<string, DemoRecording?> recordings = [];
    readonly Lock gate = new();

    public static DemoProject? Find(string? slug) => Projects.FirstOrDefault(p => p.Slug == slug);

    public static string Serialize(DemoRecording recording) => JsonSerializer.Serialize(recording, Json);

    public static DemoRecording? Deserialize(string json) => JsonSerializer.Deserialize<DemoRecording>(json, Json);

    // The pipeline's output for this demo, or null when its demo.json is missing (the demo is then not offered).
    public DemoRecording? Recording(DemoProject project)
    {
        lock (gate)
        {
            if (recordings.TryGetValue(project.Slug, out var known)) return known;
            var file = environment.WebRootFileProvider.GetFileInfo($"{project.Folder}/demo.json");
            DemoRecording? recording = null;
            if (file.Exists)
            {
                using var stream = file.CreateReadStream();
                recording = JsonSerializer.Deserialize<DemoRecording>(stream, Json);
            }
            recordings[project.Slug] = recording;
            return recording;
        }
    }

    // The landing cards: the sample first (its repeated take is hand-checked), then every demo that has its data.
    public IReadOnlyList<DemoCard> Cards()
    {
        var sample = PreviewSamples.Plan(new QueryCollection(), null);
        var cards = new List<DemoCard>
        {
            Card("Creator introduction", "Intro: one line, said twice",
                "A scientist introduces the Artemis II mission to camera and says her opening line twice. Choose the take that stays.",
                "Dr. Kelsey Young, Artemis II lunar science lead", "/demo?fresh=true", "/media/sample/sample.jpg",
                "/media/sample/sample.mp4", sample, "NASA SVS 14934"),
        };
        foreach (var project in Projects)
        {
            if (Recording(project) is not { } recording) continue;
            cards.Add(Card(project.Scenario, project.Title, project.Summary, project.Speaker, project.Href,
                project.PosterUrl, project.VideoUrl, Plan(project, recording, new QueryCollection()), project.Credit));
        }
        return cards;
    }

    static DemoCard Card(string scenario, string title, string summary, string speaker, string href, string poster,
        string video, ReviewScreen plan, string credit) =>
        new(scenario, title, summary, speaker, href, poster, video, plan.SourceMs,
            plan.Suggestions.Count(s => s.Kind == SuggestionKind.RepeatedTake),
            plan.Suggestions.Count(s => s.Kind == SuggestionKind.QuietSection),
            plan.Suggestions.Count(s => s.Kind == SuggestionKind.ExtraFootage),
            [.. plan.Suggestions.SelectMany(s => s.Kind switch
            {
                SuggestionKind.RepeatedTake => s.Takes.Select(t => new DemoMark("repeat", t.Range.Start, t.Range.End)),
                SuggestionKind.ExtraFootage => [new DemoMark("extra", s.Range.Start, s.Range.End)],
                _ => [new DemoMark("pause", s.Range.Start, s.Range.End)],
            })], credit)
        {
            SavableMs = plan.Suggestions.Sum(s => s.SavesMs),
            RepeatedLine = plan.Suggestions.FirstOrDefault(s => s.Kind == SuggestionKind.RepeatedTake)?.Takes.LastOrDefault()?.Words?.Trim(),
        };

    // The editor screen for a demo: every suggestion starts pending, as it does after a real analysis, and each choice
    // the visitor makes is carried in the address (d1=t2&d2=removed), exactly like the sample.
    public static ReviewScreen Plan(DemoProject project, DemoRecording recording, IQueryCollection query)
    {
        var suggestions = recording.Suggestions.Select((s, index) => new Suggestion(index + 1, s.Kind,
            new TimeRange(s.StartMs, s.EndMs), Decision.Pending, s.Reason)
        {
            Takes = [.. s.Takes.Select(t => new Take(t.Number, new TimeRange(t.StartMs, t.EndMs), t.Words))],
            Flag = s.Flag,
        }).ToList();
        for (var i = 0; i < suggestions.Count; i++)
        {
            var choice = query[$"d{suggestions[i].Number}"].ToString();
            if (choice.Length > 0) suggestions[i] = PreviewSamples.Decide(suggestions[i], choice);
        }

        var suffix = QueryString.Create(suggestions.Select(s => new KeyValuePair<string, string?>($"d{s.Number}", PreviewSamples.Choice(s))));
        return new ReviewScreen
        {
            Title = project.Title,
            Plan = 1,
            SourceMs = recording.SourceMs,
            ExportName = $"{project.Slug}-cut.mp4",
            TranscriptRevision = 1,
            Transcript = TranscriptState.Ready,
            Sections = [.. recording.Sections.Select(s => new Section(s.Name, new TimeRange(s.StartMs, s.EndMs)))],
            Suggestions = suggestions,
            Segments = [.. recording.Transcript.Select(l => new TranscriptSegment(
                l.StartMs is { } start && l.EndMs is { } end && end > start ? new TimeRange(start, end) : null,
                l.Text, Uncertain: l.Uncertain))],
            AnalysisNotes = recording.Analysis.Notes,
            Analyzed = true,
            SourceHref = $"{project.Href}{suffix}",
            PlanHref = $"{project.Href}/export{suffix}",
            ExportHref = $"{project.Href}/export{suffix}",
            VideoUrl = project.VideoUrl,
            PosterUrl = project.PosterUrl,
            PeaksUrl = project.PeaksUrl,
        };
    }

    public static ExportScreen Export(DemoRecording recording, ReviewScreen plan) => new()
    {
        Plan = plan,
        Render = JobState.Queued,
        SourceWidth = recording.Width,
        SourceHeight = recording.Height,
        Sizes = RoughCut.Web.Rendering.ExportService.SizesFor(recording.Height),
    };
}
