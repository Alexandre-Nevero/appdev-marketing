using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RoughCut.Web.Plans;

public sealed record SnapshotSettings(int Analysis, double ThresholdDbfs, long MinimumMs, long HandleMs);

public sealed record SnapshotDecision(Guid Candidate, string Kind, string Choice, IReadOnlyList<PlanRange> Removed,
    bool FlagsAcknowledged);

public sealed record SnapshotFacts(string SourceSha256, long SourceMs, int? TranscriptRevision, int PlanRevision,
    IReadOnlyList<PlanRange> Removed, IReadOnlyList<PlanRange> Kept)
{
    // The frozen detector settings (null before any analysis) and decisions the approval was given for.
    public SnapshotSettings? Settings { get; init; }
    public IReadOnlyList<SnapshotDecision> Decisions { get; init; } = [];
}

// FRD §6.2: the exact thing an approval binds to. Version 1 of a deterministic serialization: compact UTF-8
// JSON written field by field in this fixed order, so the same plan always gives the same bytes and digest.
// Settings and decisions are written only when an analysis exists; before that they are {} and [].
public static class PlanSnapshot
{
    public const string Format = "roughcut-approval/1";

    public static string Canonical(string sourceSha256, long sourceMs, int? transcriptRevision, int planRevision,
        IReadOnlyList<PlanRange> removed, IReadOnlyList<PlanRange> kept,
        SnapshotSettings? settings = null, IReadOnlyList<SnapshotDecision>? decisions = null)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("format", Format);

            json.WriteStartObject("source");
            json.WriteString("sha256", sourceSha256);
            json.WriteNumber("durationMs", sourceMs);
            json.WriteEndObject();

            // Transcript unavailable is an explicit state, never an invented empty transcript (F-005).
            json.WriteStartObject("transcript");
            json.WriteString("state", transcriptRevision is null ? "unavailable" : "ready");
            if (transcriptRevision is { } number) json.WriteNumber("revision", number);
            json.WriteEndObject();

            // The detector settings of the analysis whose suggestions were decided; {} before any analysis.
            json.WriteStartObject("settings");
            if (settings is not null)
            {
                json.WriteNumber("analysis", settings.Analysis);
                json.WriteNumber("thresholdDbfs", settings.ThresholdDbfs);
                json.WriteNumber("minimumMs", settings.MinimumMs);
                json.WriteNumber("handleMs", settings.HandleMs);
            }
            json.WriteEndObject();

            // Every decision on a current suggestion, ordered by suggestion ID.
            json.WriteStartArray("decisions");
            foreach (var decision in (decisions ?? []).OrderBy(d => d.Candidate.ToString(), StringComparer.Ordinal))
            {
                json.WriteStartObject();
                json.WriteString("candidate", decision.Candidate.ToString());
                json.WriteString("kind", decision.Kind);
                json.WriteString("choice", decision.Choice);
                Ranges(json, "removed", decision.Removed);
                json.WriteBoolean("flagsAcknowledged", decision.FlagsAcknowledged);
                json.WriteEndObject();
            }
            json.WriteEndArray();

            json.WriteStartObject("plan");
            json.WriteNumber("revision", planRevision);
            Ranges(json, "removed", removed);
            Ranges(json, "kept", kept);
            json.WriteEndObject();

            // Approval is only ever saved with this acknowledgement given (ERR-008 otherwise).
            json.WriteStartObject("acknowledgements");
            json.WriteBoolean("sourceContextAndJoinsReviewed", true);
            json.WriteEndObject();

            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    // Reads back a snapshot this app wrote and saved with an approval (never client input).
    public static SnapshotFacts Read(string canonical)
    {
        using var document = JsonDocument.Parse(canonical);
        var root = document.RootElement;
        if (root.GetProperty("format").GetString() != Format)
            throw new FormatException("Unknown approval snapshot format.");
        var transcript = root.GetProperty("transcript");
        var plan = root.GetProperty("plan");
        var settings = root.GetProperty("settings");
        return new SnapshotFacts(
            root.GetProperty("source").GetProperty("sha256").GetString()!,
            root.GetProperty("source").GetProperty("durationMs").GetInt64(),
            transcript.TryGetProperty("revision", out var revision) ? revision.GetInt32() : null,
            plan.GetProperty("revision").GetInt32(),
            ReadRanges(plan.GetProperty("removed")),
            ReadRanges(plan.GetProperty("kept")))
        {
            Settings = settings.TryGetProperty("analysis", out var analysis)
                ? new SnapshotSettings(analysis.GetInt32(), settings.GetProperty("thresholdDbfs").GetDouble(),
                    settings.GetProperty("minimumMs").GetInt64(), settings.GetProperty("handleMs").GetInt64())
                : null,
            Decisions = [.. root.GetProperty("decisions").EnumerateArray().Select(d => new SnapshotDecision(
                Guid.Parse(d.GetProperty("candidate").GetString()!), d.GetProperty("kind").GetString()!,
                d.GetProperty("choice").GetString()!, ReadRanges(d.GetProperty("removed")),
                d.GetProperty("flagsAcknowledged").GetBoolean()))],
        };
    }

    static List<PlanRange> ReadRanges(JsonElement ranges) =>
        [.. ranges.EnumerateArray().Select(r => new PlanRange(r[0].GetInt64(), r[1].GetInt64()))];

    public static string Digest(string canonical) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));

    static void Ranges(Utf8JsonWriter json, string name, IReadOnlyList<PlanRange> ranges)
    {
        json.WriteStartArray(name);
        foreach (var range in ranges)
        {
            json.WriteStartArray();
            json.WriteNumberValue(range.StartMs);
            json.WriteNumberValue(range.EndMs);
            json.WriteEndArray();
        }
        json.WriteEndArray();
    }
}
