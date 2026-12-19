using System.Buffers.Binary;
using RoughCut.Web.Transcription;

namespace RoughCut.Web.Tests;

// Each word keeps whisper's approximate times plus where a cut before and after it falls: the quietest 10 ms near
// the word's edge, so a take is cut in a pause rather than through a syllable (FRD F-002: times stay approximate).
public sealed class WordTimesTests
{
    static WhisperLine Line(params (string Text, long Start, long End)[] words) =>
        new(words[0].Start, words[^1].End, string.Join(' ', words.Select(w => w.Text)), true, null,
            [.. words.Select(w => new WhisperWord(w.Text, w.Start, w.End))]);

    // Loud everywhere except the given 10 ms frames.
    static float[] Levels(long durationMs, params long[] quietFramesAtMs)
    {
        var levels = Enumerable.Repeat(1000f, (int)(durationMs / 10)).ToArray();
        foreach (var ms in quietFramesAtMs) levels[ms / 10] = 1f;
        return levels;
    }

    [Test]
    public void A_cut_falls_in_the_quietest_moment_between_two_words()
    {
        // Arrange
        var lines = new[] { Line(("first", 1_000, 1_200), ("flight", 1_300, 1_500)) };

        // Act
        var words = WordTimes.Place(lines, Levels(3_000, 1_240), 3_000)[0]!;

        // Assert
        Assert.That(words[0].CutAfterMs, Is.EqualTo(1_245));          // the centre of the quiet frame at 1240-1250
        Assert.That(words[1].CutBeforeMs, Is.EqualTo(1_245));         // the same cut, seen from the next word
    }

    [Test]
    public void Without_the_audio_a_cut_falls_in_the_middle_of_the_gap()
    {
        // Arrange
        var lines = new[] { Line(("first", 1_000, 1_200), ("flight", 1_300, 1_500)) };

        // Act
        var words = WordTimes.Place(lines, null, 3_000)[0]!;

        // Assert
        Assert.That(words[0].CutAfterMs, Is.EqualTo(1_250));
    }

    [Test]
    public void Cuts_cross_lines_stay_in_order_and_inside_the_recording()
    {
        // Arrange
        var lines = new[]
        {
            Line(("one", 0, 400), ("two", 500, 900)),
            new WhisperLine(null, null, "unusable", false),
            Line(("three", 900, 1_400)),
        };

        // Act
        var placed = WordTimes.Place(lines, Levels(1_500, 450, 1_480), 1_500);

        // Assert
        Assert.That(placed[1], Is.Null);
        var cuts = placed.Where(l => l is not null).SelectMany(l => l!).SelectMany(w => new[] { w.CutBeforeMs, w.CutAfterMs }).ToList();
        Assert.That(cuts, Is.Ordered);
        Assert.That(cuts.First(), Is.GreaterThanOrEqualTo(0));
        Assert.That(cuts.Last(), Is.LessThanOrEqualTo(1_500));
        Assert.That(placed[0]![1].CutAfterMs, Is.EqualTo(placed[2]![0].CutBeforeMs), "the line break is one cut");
    }

    [Test]
    public void Words_survive_the_trip_through_the_database_column()
    {
        // Act
        IReadOnlyList<TranscriptWord> words = [new("Artemis", 0, 920, 0, 925), new("II,", 920, 1_200, 925, 1_245)];

        // Assert
        Assert.That(WordTimes.Parse(WordTimes.Serialize(words)), Is.EqualTo(words));
        Assert.That(WordTimes.Serialize([]), Is.Null);
        Assert.That(WordTimes.Parse(null), Is.Null);
        Assert.That(WordTimes.Parse("not json"), Is.Null);
    }

    [Test]
    public void Loudness_is_read_per_10_ms_from_the_extracted_audio()
    {
        // Arrange
        // 16 kHz mono, 16-bit: 30 ms of silence, then 20 ms at a steady level of 1000.
        var samples = Enumerable.Repeat((short)0, 480).Concat(Enumerable.Repeat((short)1000, 320)).ToArray();

        // Act
        var levels = WordTimes.Levels(Wav(samples, rate: 16_000))!;

        // Assert
        Assert.That(levels, Has.Length.EqualTo(5));
        Assert.That(levels.Take(3), Is.All.EqualTo(0f));
        Assert.That(levels.Skip(3), Is.All.EqualTo(1000f).Within(0.01f));
        Assert.That(WordTimes.Levels("not a wav file"u8.ToArray()), Is.Null);
    }

    // A minimal RIFF WAV, with an extra chunk before the data as FFmpeg writes one.
    static byte[] Wav(short[] samples, int rate)
    {
        using var stream = new MemoryStream();
        void Ascii(string text) => stream.Write(System.Text.Encoding.ASCII.GetBytes(text));
        void U32(uint value) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, value); stream.Write(b); }
        void U16(ushort value) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, value); stream.Write(b); }
        Ascii("RIFF"); U32(0); Ascii("WAVE");
        Ascii("fmt "); U32(16); U16(1); U16(1); U32((uint)rate); U32((uint)rate * 2); U16(2); U16(16);
        Ascii("LIST"); U32(4); Ascii("INFO");
        Ascii("data"); U32((uint)samples.Length * 2);
        foreach (var sample in samples) U16((ushort)sample);
        return stream.ToArray();
    }
}
