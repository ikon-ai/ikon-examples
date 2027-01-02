namespace Ikon.App.Demake;

/// <summary>
/// A speech voice: the SAM school of parameters — Pitch, Speed, Throat, Mouth
/// were SAM's own four knobs — plus breath, droop and wobble. All of it
/// reshapes the same 35-phoneme formant ROM; there is no way to make the chip
/// NOT sound robotic, only to choose which robot. Start from a preset and
/// bend it: <c>Voice.Giant with { PitchHz = 50 }</c>.
/// </summary>
public sealed record Voice
{
    /// <summary>Glottis base frequency.</summary>
    public int PitchHz { get; init; } = 110;

    /// <summary>Phoneme duration scale; 2.0 talks twice as fast.</summary>
    public double Speed { get; init; } = 1.0;

    /// <summary>Scales every formant — the length of the vocal tract. Small throat, small robot.</summary>
    public double Throat { get; init; } = 1.0;

    /// <summary>Scales the second formant — how far the mouth articulates.</summary>
    public double Mouth { get; init; } = 1.0;

    /// <summary>0-1 noise mixed into voiced phonemes; 1.0 is a whisper.</summary>
    public double Breath { get; init; }

    /// <summary>Pitch fall per second as a fraction — the machine running down.</summary>
    public double Droop { get; init; } = 0.06;

    /// <summary>0-1 slow glottis vibrato.</summary>
    public double Wobble { get; init; }

    /// <summary>One mouth: a new utterance cuts the previous one off. Set false to overlap.</summary>
    public bool Interrupt { get; init; } = true;

    /// <summary>The stock announcer — exactly the chip's original voice.</summary>
    public static readonly Voice Narrator = new();

    public static readonly Voice Computer = new() { PitchHz = 90, Speed = 0.9, Throat = 0.9, Droop = 0 };

    public static readonly Voice Pilot = new() { PitchHz = 130, Speed = 1.25, Breath = 0.15 };

    public static readonly Voice Gremlin = new() { PitchHz = 190, Speed = 1.3, Throat = 1.35, Mouth = 1.2, Wobble = 0.3 };

    public static readonly Voice Giant = new() { PitchHz = 60, Speed = 0.7, Throat = 0.7, Mouth = 0.85 };

    public static readonly Voice Whisper = new() { Breath = 1.0, Wobble = 0.1 };
}
