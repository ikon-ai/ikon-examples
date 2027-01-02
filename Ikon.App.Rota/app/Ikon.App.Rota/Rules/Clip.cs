/// <summary>What somebody said into the microphone for one wish: 16-bit samples, one channel, 16,000 a second.</summary>
public static class Clip
{
    public const int Rate = 16000;

    /// <summary>A recording shorter than this is a click, so it is not sent to a recognizer.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.4);

    /// <summary>The page stops recording here, so one press never costs more than this much listening.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(12);

    /// <summary>The page ends a recording after the block of sound that reaches the longest length, so one that ran its full length is a little longer. This much more is still heard, cut at the longest.</summary>
    public static readonly TimeSpan Spare = TimeSpan.FromSeconds(1);

    /// <summary>The most characters of base64 that are read at all: the longest recording and what it may run over.</summary>
    public static readonly int MostCharacters = ((int)((Longest + Spare).TotalSeconds * Rate * 2) + 2) / 3 * 4;

    public static TimeSpan Length(int bytes) => TimeSpan.FromSeconds(bytes / 2 / (double)Rate);

    /// <returns>Why nobody listens to a recording of this many bytes, or null. One that ran a little over the longest is heard, cut there (<see cref="Cut"/>); one that is longer than the page can send is refused.</returns>
    public static string? WhyNot(int bytes) => Length(bytes) < Shortest ? "The recording was too short to hear."
        : Length(bytes) > Longest + Spare ? "The recording was too long. Say one wish in a sentence or two."
        : null;

    /// <summary>The recording up to the longest length. What comes after is not heard, so a press never costs more listening than that.</summary>
    public static ReadOnlySpan<byte> Cut(ReadOnlySpan<byte> bytes) => bytes.Length <= (int)(Longest.TotalSeconds * Rate) * 2 ? bytes : bytes[..((int)(Longest.TotalSeconds * Rate) * 2)];

    public static float[] Samples(ReadOnlySpan<byte> bytes)
    {
        var samples = new float[bytes.Length / 2];

        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(bytes.Slice(i * 2, 2)) / 32768f;
        }

        return samples;
    }
}
