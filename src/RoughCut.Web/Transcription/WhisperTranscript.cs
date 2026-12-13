using System.Text;
using System.Text.Json;

namespace RoughCut.Web.Transcription;

// One recognised segment in source milliseconds. Available is false when its times cannot be trusted;
// then both times are null (never zero) and the words are kept for reading only. Words: each word with whisper's
// approximate token times, or null when they are missing or out of order (then the line is only usable whole).
public sealed record WhisperLine(long? StartMs, long? EndMs, string Text, bool Available, bool? LowConfidence = null,
    IReadOnlyList<WhisperWord>? Words = null);

// One recognised word and its approximate times (FRD F-002: approximate, never a word-level accuracy claim).
public sealed record WhisperWord(string Text, long StartMs, long EndMs);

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
                lines.Add(usable
                    ? new WhisperLine(start, end, text, true, unsure, Words(segment, sourceDurationMs))
                    : new WhisperLine(null, null, text, false, unsure));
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

    // The words of a segment from its token offsets. Whisper splits words into pieces: a token without a leading space
    // continues the word before it ("Artem" + "is"), so punctuation stays with its word; its [_..._] markers are not
    // words. Null when any time is missing, outside the recording or out of order, so bad times are never used.
    static IReadOnlyList<WhisperWord>? Words(JsonElement segment, long sourceDurationMs)
    {
        if (!segment.TryGetProperty("tokens", out var tokens) || tokens.ValueKind != JsonValueKind.Array) return null;
        var pieces = new List<(StringBuilder Text, long Start, long End)>();
        foreach (var token in tokens.EnumerateArray())
        {
            var text = token.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";
            if (text.Length == 0 || text.StartsWith("[_")) continue;
            if (Offset(token, "from") is not { } from || Offset(token, "to") is not { } to
                || from < 0 || to < from || to > sourceDurationMs) return null;
            if (pieces.Count == 0 || text.StartsWith(' '))
                pieces.Add((new StringBuilder(text.Trim()), from, to));
            else
            {
                // Punctuation joins the word but not its time: whisper times it in the pause that follows.
                var last = pieces[^1];
                last.Text.Append(text);
                pieces[^1] = (last.Text, last.Start, text.Any(char.IsLetterOrDigit) ? Math.Max(last.End, to) : last.End);
            }
        }
        var words = pieces.Select(p => new WhisperWord(p.Text.ToString(), p.Start, p.End))
            .Where(w => w.Text.Any(char.IsLetterOrDigit)).ToList();
        for (var i = 1; i < words.Count; i++)
            if (words[i].StartMs < words[i - 1].StartMs) return null;
        return words.Count > 0 ? words : null;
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
