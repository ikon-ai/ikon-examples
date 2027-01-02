/// <summary>The sound of one press of the button to talk. It takes no more than the longest press, however long the button is held.</summary>
/// <param name="longest">The longest press that is listened to.</param>
public sealed class Press(int rate, int channels, TimeSpan longest)
{
    /// <summary>A press shorter than this is a slip of the thumb, and no recognizer gets it.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.3);

    private readonly long _most = (long)(longest.TotalSeconds * rate * Math.Max(1, channels));
    private readonly List<float> _samples = [];

    public int Rate => rate;

    public int Channels => Math.Max(1, channels);

    public TimeSpan Length => TimeSpan.FromSeconds(_samples.Count / (double)(rate * Channels));

    public bool IsWorthHearing => Length >= Shortest;

    /// <summary>Adds what the microphone has sent. What comes after the longest press is dropped.</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        var room = (int)Math.Min(samples.Length, _most - _samples.Count);

        if (room > 0)
        {
            _samples.AddRange(samples[..room]);
        }
    }

    public float[] Sound() => [.. _samples];
}
