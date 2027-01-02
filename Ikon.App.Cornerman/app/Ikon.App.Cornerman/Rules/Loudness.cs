/// <summary>How loud somebody is, compared with how they usually speak. Microphones differ too much for anything else.</summary>
public sealed class Loudness
{
    /// <summary>Decibels between a normal voice and a real shout.</summary>
    public const double Shout = 12;

    private const double Silence = -52;
    private const double SilentAfter = 0.35;

    // The words of a voice arrive about half a second after it, and then it still has to be known whose they were
    private const double WordsArriveWithin = 1;

    // A command is as loud as the loudest part of its word, and the word is understood up to a second after it
    private const double Memory = 1.6;

    private readonly Queue<(double At, double Level)> _recent = new();
    private double _usual = -27;
    private double _time;
    private double _voiceAt = -9;

    /// <summary>Somebody makes a sound now, or did a moment ago.</summary>
    public bool IsVoiced => _time - _voiceAt < SilentAfter;

    /// <summary>Seconds since the last sound.</summary>
    public double Quiet => _time - _voiceAt;

    /// <summary>Decibels above the usual voice, in the last moment.</summary>
    public double Above => (_recent.Count == 0 ? Silence : _recent.Max(r => r.Level)) - _usual;

    /// <summary>-1 for a whisper, 0 for the usual voice and 1 for a real shout.</summary>
    public double Loud => Math.Clamp(Above / Shout, -1, 1);

    /// <param name="samples">Sound from -1 to 1.</param>
    /// <returns>True when a voice has just begun.</returns>
    public bool Hear(ReadOnlySpan<float> samples, double seconds)
    {
        var sum = 0.0;

        foreach (var s in samples)
        {
            sum += s * s;
        }

        var level = samples.Length == 0 ? -99 : 10 * Math.Log10(sum / samples.Length + 1e-10);
        _time += seconds;

        while (_recent.Count > 0 && _recent.Peek().At < _time - Memory)
        {
            _recent.Dequeue();
        }

        if (level < Math.Max(Silence, _usual - 24))
        {
            return false;
        }

        var hasBegun = !IsVoiced;
        _voiceAt = _time;
        _recent.Enqueue((_time, level));

        // Follows the voice over some ten seconds of speech, so that one shout is still a shout
        _usual += (level - _usual) * Math.Min(1, seconds * 0.12);
        return hasBegun;
    }

    /// <summary>Two people in one room are heard by both microphones. The words belong to the one where they are clearly louder.</summary>
    public static bool IsEcho(Loudness mine, Loudness other) => other.Quiet < WordsArriveWithin && other.Above - mine.Above > 6;
}
