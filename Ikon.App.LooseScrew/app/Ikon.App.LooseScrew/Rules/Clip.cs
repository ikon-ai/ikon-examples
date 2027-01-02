/// <summary>A few seconds of sound that a page heard while it listened hands-free: 16-bit samples, one channel, 16,000 a second.</summary>
public static class Clip
{
    public const int Rate = 16000;

    /// <summary>Shorter than this is a knock or a click, and no recognizer gets it.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.3);

    /// <summary>The page sends no piece longer than this, so one piece never costs more than this much listening. Sound that goes on for longer is not sent at all, and the page says so.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    /// <summary>The most characters of base64 that a piece of the longest length takes, with a little to spare.</summary>
    public static readonly int MostCharacters = (int)(Longest.TotalSeconds * Rate * 2 * 4 / 3) + 16;

    public static TimeSpan Length(int bytes) => TimeSpan.FromSeconds(bytes / 2 / (double)Rate);

    /// <returns>Why nobody listens to a piece of this many bytes, or null. A piece that is too long is refused whole: it is never cut and then heard in part.</returns>
    public static string? WhyNot(int bytes) => Length(bytes) < Shortest ? "That was too short to hear."
        : Length(bytes) > Longest + TimeSpan.FromSeconds(0.25) ? "That was too long to listen to. Say it in a few words."
        : null;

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
