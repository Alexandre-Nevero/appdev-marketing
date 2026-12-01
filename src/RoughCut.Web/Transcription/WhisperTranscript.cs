using System.Text.Json;

namespace RoughCut.Web.Transcription;

// One recognised segment in source milliseconds. Available is false when its times cannot be trusted;
// then both times are null (never zero) and the words are kept for reading only.
public sealed record WhisperLine(long? StartMs, long? EndMs, string Text, bool Available, bool? LowConfidence = null);

public sealed record WhisperResult(string? Language, IReadOnlyList<WhisperLine> Lines);

// Reads the JSON that `whisper-cli -ojf` writes (FRD F-002).
public static class WhisperTranscript
{
    // Returns null when the output is not a whisper transcript at all.
    public static WhisperResult? Parse(string json, long sourceDurationMs)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("transcription", out var segments) || segments.ValueKind != JsonValueKind.Array)
                return null;

            var language = root.TryGetProperty("result", out var result) && result.TryGetProperty("language", out var lang)
                ? lang.GetString()
                : null;

            var lines = new List<WhisperLine>();
            foreach (var segment in segments.EnumerateArray())
            {
                var text = segment.TryGetProperty("text", out var t) ? (t.GetString() ?? "").Trim() : "";
                if (text.Length == 0) continue;   // nothing was said here

                var (start, end) = (Offset(segment, "from"), Offset(segment, "to"));
                var usable = start is >= 0 && end is { } e && e > start && e <= sourceDurationMs;
                var unsure = LowConfidence(segment);
                lines.Add(usable ? new WhisperLine(start, end, text, true, unsure) : new WhisperLine(null, null, text, false, unsure));
            }
            return new WhisperResult(language, lines);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Below this token probability a recognised word counts as unsure. A team assumption (the specs name no
    // number); it only decides which lines are flagged for a closer look and never removes or keeps anything.
    public const double UnsureBelow = 0.5;

    // From the per-token scores that `-ojf` writes. True: some word scored below UnsureBelow. False: every word
    // was scored and none was below. Null: not measured (no scored words), never assumed to be fine.
    // Punctuation and whisper's own [_..._] markers are not words and are ignored.
    static bool? LowConfidence(JsonElement segment)
    {
        if (!segment.TryGetProperty("tokens", out var tokens) || tokens.ValueKind != JsonValueKind.Array) return null;
        var words = 0;
        var allScored = true;
        foreach (var token in tokens.EnumerateArray())
        {
            var text = token.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";
            if (text.StartsWith("[_") || !text.Any(char.IsLetterOrDigit)) continue;
            words++;
            if (token.TryGetProperty("p", out var p) && p.ValueKind == JsonValueKind.Number)
            {
                if (p.GetDouble() < UnsureBelow) return true;
            }
            else allScored = false;
        }
        return words > 0 && allScored ? false : null;
    }

    // An offset counts only when it is a whole number; anything else is treated as missing.
    static long? Offset(JsonElement segment, string name) =>
        segment.TryGetProperty("offsets", out var offsets)
        && offsets.ValueKind == JsonValueKind.Object
        && offsets.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var ms)
            ? ms
            : null;
}
