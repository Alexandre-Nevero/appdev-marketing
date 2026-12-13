using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RoughCut.Web.Transcription;

// One recognised word, with whisper's approximate times (FRD F-002: approximate, never a word-level accuracy claim)
// and where a cut before and after it falls: the quietest 10 ms near each edge, so a take that starts or ends at this
// word is cut in a pause rather than through a syllable. All in source milliseconds.
public sealed record TranscriptWord(
    [property: JsonPropertyName("t")] string Text,
    [property: JsonPropertyName("s")] long StartMs,
    [property: JsonPropertyName("e")] long EndMs,
    [property: JsonPropertyName("b")] long CutBeforeMs,
    [property: JsonPropertyName("a")] long CutAfterMs);

public static class WordTimes
{
    const int FrameMs = 10;
    // How far a cut may move from a word's edge to find a pause, into the gap and into the word itself.
    const long Reach = 150, IntoWord = 50;

    // TranscriptLine.Words holds the line's words as compact JSON; null when the line has no usable word times.
    public static string? Serialize(IReadOnlyList<TranscriptWord>? words) =>
        words is { Count: > 0 } ? JsonSerializer.Serialize(words) : null;

    public static IReadOnlyList<TranscriptWord>? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<List<TranscriptWord>>(json); }
        catch (JsonException) { return null; }
    }

    // Cut points for the words of every line, in transcript order (lines without words stay null). levels: the audio's
    // loudness, one value per 10 ms (Levels); null when it could not be read, and then cuts fall in the middle of
    // the gap between words, or on the word's edge when there is none.
    public static IReadOnlyList<IReadOnlyList<TranscriptWord>?> Place(IReadOnlyList<WhisperLine> lines, float[]? levels, long durationMs)
    {
        var all = lines.SelectMany((line, index) => (line.Words ?? []).Select(word => (index, word))).ToList();
        var cuts = new long[all.Count + 1];
        for (var k = 0; k <= all.Count; k++)
        {
            // The boundary before word k (k == all.Count: after the last word).
            var before = k > 0 ? all[k - 1].word : null;
            var after = k < all.Count ? all[k].word : null;
            var gapStart = before?.EndMs ?? Math.Max(0, after!.StartMs - Reach);
            var gapEnd = after?.StartMs ?? Math.Min(durationMs, before!.EndMs + Reach);
            var lo = Math.Max(before?.StartMs + 1 ?? 0, Math.Min(gapStart, gapEnd) - (before is null ? 0 : IntoWord));
            var hi = Math.Min(after?.EndMs ?? durationMs, Math.Max(gapStart, gapEnd) + (after is null ? 0 : IntoWord));
            var cut = Quietest(levels, lo, hi) ?? (gapStart <= gapEnd ? (gapStart + gapEnd) / 2 : after?.StartMs ?? gapStart);
            cuts[k] = Math.Clamp(Math.Max(cut, k > 0 ? cuts[k - 1] : 0), 0, durationMs);
        }

        var placed = new List<TranscriptWord>?[lines.Count];
        for (var k = 0; k < all.Count; k++)
        {
            var (index, word) = all[k];
            (placed[index] ??= []).Add(new TranscriptWord(word.Text, word.StartMs, word.EndMs, cuts[k], cuts[k + 1]));
        }
        return placed;
    }

    // The centre of the quietest 10 ms frame that lies inside [lo, hi], or null without levels or frames there.
    static long? Quietest(float[]? levels, long lo, long hi)
    {
        if (levels is null || hi < lo) return null;
        long? best = null;
        var quietest = float.MaxValue;
        for (var frame = Math.Max(0, lo / FrameMs); frame < levels.Length && frame * FrameMs + FrameMs <= hi + FrameMs; frame++)
        {
            var centre = frame * FrameMs + FrameMs / 2;
            if (centre < lo || centre > hi) continue;
            if (levels[frame] < quietest) (quietest, best) = (levels[frame], centre);
        }
        return best;
    }

    // Loudness per 10 ms (root mean square) of a 16-bit PCM WAV file, as the transcription job extracts it. Null when
    // the file is not that kind of WAV.
    public static float[]? Levels(byte[] wav)
    {
        if (wav.Length < 12 || !wav.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !wav.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return null;
        int? rate = null, channels = null;
        var position = 12;
        while (position + 8 <= wav.Length)
        {
            var id = wav.AsSpan(position, 4);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(wav.AsSpan(position + 4, 4));
            var body = position + 8;
            if (id.SequenceEqual("fmt "u8) && body + 16 <= wav.Length)
            {
                var format = BinaryPrimitives.ReadUInt16LittleEndian(wav.AsSpan(body, 2));
                var bits = BinaryPrimitives.ReadUInt16LittleEndian(wav.AsSpan(body + 14, 2));
                if (format != 1 || bits != 16) return null;
                channels = BinaryPrimitives.ReadUInt16LittleEndian(wav.AsSpan(body + 2, 2));
                rate = (int)BinaryPrimitives.ReadUInt32LittleEndian(wav.AsSpan(body + 4, 4));
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (rate is not > 0 || channels is not > 0) return null;
                var end = (int)Math.Min(wav.Length, (long)body + size);
                var samplesPerFrame = rate.Value * channels.Value * FrameMs / 1000;
                var frames = (end - body) / 2 / samplesPerFrame;
                var levels = new float[frames];
                for (var f = 0; f < frames; f++)
                {
                    double sum = 0;
                    var start = body + f * samplesPerFrame * 2;
                    for (var s = 0; s < samplesPerFrame; s++)
                    {
                        double sample = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(start + s * 2, 2));
                        sum += sample * sample;
                    }
                    levels[f] = (float)Math.Sqrt(sum / samplesPerFrame);
                }
                return levels;
            }
            position = body + (int)Math.Min(size + (size & 1), int.MaxValue - body);   // chunks are padded to even sizes
        }
        return null;
    }
}
