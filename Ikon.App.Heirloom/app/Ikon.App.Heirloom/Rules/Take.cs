/// <summary>
/// One piece of what the microphone sends while it is open. It is never longer than the longest piece, and it ends at a pause when there is one near its end.
/// The sound is kept as one channel, at 16 kHz when the microphone's rate is a multiple of that, so that a long piece stays small in memory.
/// When a piece is full, the caller sends it to be written down and begins the next, so a teller can talk for as long as they like and every piece is counted on its own.
/// </summary>
/// <param name="longest">The longest piece that is listened to in one go.</param>
public sealed class Take(int rate, int channels, TimeSpan longest)
{
    /// <summary>The rate the sound is kept at when the microphone's rate is a whole multiple of it. Speech needs no more.</summary>
    public const int Kept = 16000;

    /// <summary>A piece shorter than this is a slip of the thumb, and no recognizer gets it.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.4);

    private readonly int _channels = Math.Max(1, channels);
    private readonly int _step = rate > Kept && rate % Kept == 0 ? rate / Kept : 1;
    private readonly List<float> _samples = [];
    private float _sum;
    private int _count;
    private int _quiet;
    private int _loud;

    public int Rate => rate / _step;

    private long Most => (long)(longest.TotalSeconds * Rate);

    public TimeSpan Length => TimeSpan.FromSeconds(_samples.Count / (double)Rate);

    /// <summary>A piece shorter than a slip of the thumb, or with no sound in it, goes to no recognizer: there is nothing to write down, and a silent room is nobody's story.</summary>
    public bool IsWorthHearing => Length >= Shortest && HasSound;

    /// <summary>Whether anybody made a sound in it: a tenth of a second of samples above the quiet, all told.</summary>
    public bool HasSound => _loud >= Rate / 10;

    /// <summary>How long it has been quiet at the end of the piece. For a piece without any sound, that is all of it.</summary>
    public TimeSpan QuietAtEnd => TimeSpan.FromSeconds(_quiet / (double)Rate);

    /// <summary>How long nobody has made a sound, when it had been quiet for this long before the piece began.</summary>
    public TimeSpan QuietFor(TimeSpan before) => _quiet >= _samples.Count ? before + QuietAtEnd : QuietAtEnd;

    /// <summary>
    /// A piece ends at its longest. Once it has four fifths of that, it ends at the first pause in the talking, so that the cut falls between words and not inside one.
    /// </summary>
    public bool IsFull => _samples.Count >= Most || _samples.Count >= Most * 4 / 5 && _quiet >= Rate * Pause.TotalSeconds;

    /// <summary>This long without a sound is a pause.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.35);

    /// <summary>Below this, a sample is no sound. A microphone with noise suppression sends far less between words.</summary>
    public const float Quiet = 0.01f;

    /// <summary>Adds what the microphone has sent, until the piece is full.</summary>
    /// <returns>How many of the samples were taken. The rest belongs to the next piece.</returns>
    public int Add(ReadOnlySpan<float> samples)
    {
        var taken = 0;
        var group = _channels * _step;

        while (taken < samples.Length && !IsFull)
        {
            _sum += samples[taken++];

            if (++_count == group)
            {
                var sample = _sum / group;
                _samples.Add(sample);
                var isQuiet = Math.Abs(sample) < Quiet;
                _quiet = isQuiet ? _quiet + 1 : 0;
                _loud += isQuiet ? 0 : 1;
                (_sum, _count) = (0, 0);
            }
        }

        return taken;
    }

    public float[] Sound() => [.. _samples];
}
