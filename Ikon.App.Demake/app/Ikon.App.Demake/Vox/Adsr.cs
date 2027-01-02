namespace Ikon.App.Demake;

/// <summary>
/// A VOX2 hardware envelope: four SID-style rate nibbles (0-15). Attack is
/// linear to peak, decay falls exponentially to the sustain level, release
/// falls exponentially to silence when the voice stops being asserted. The
/// nibble-to-time tables are the SID's own and live in the client silicon;
/// <see cref="LevelAt"/> approximates them server-side for VU meters.
/// </summary>
public readonly record struct Adsr(int Attack, int Decay, int Sustain, int Release)
{
    /// <summary>Instant on, full sustain, ~24ms release — the legacy VOX sound.</summary>
    public static readonly Adsr Flat = new(0, 0, 15, 1);

    /// <summary>Instant on, quick fall to a singing tail.</summary>
    public static readonly Adsr Pluck = new(0, 6, 6, 3);

    /// <summary>Slow swell, high sustain, long tail.</summary>
    public static readonly Adsr Pad = new(10, 4, 12, 9);

    /// <summary>Instant on, falls to nothing — drums and zaps.</summary>
    public static readonly Adsr Perc = new(0, 5, 0, 5);

    /// <summary>Fast on, holds while asserted, honest release.</summary>
    public static readonly Adsr Organ = new(1, 0, 15, 4);

    /// <summary>How long this envelope takes to climb to its peak, in milliseconds.</summary>
    public int AttackMilliseconds => AttackMs[Math.Clamp(Attack, 0, 15)];

    private static readonly int[] AttackMs =
        [2, 8, 16, 24, 38, 56, 68, 80, 100, 250, 500, 800, 1000, 3000, 5000, 8000];

    private static readonly int[] DecayMs =
        [6, 24, 48, 72, 114, 168, 204, 240, 300, 750, 1500, 2400, 3000, 9000, 15000, 24000];

    /// <summary>
    /// The envelope level (0-1) an asserted voice has reached after holding for
    /// the given number of 60Hz frames — a piecewise approximation of the
    /// client's per-sample envelope, good enough for meters.
    /// </summary>
    public double LevelAt(int framesHeld)
    {
        var ms = framesHeld * 1000.0 / Demake64.TicksPerSecond;
        var attackMs = AttackMs[Math.Clamp(Attack, 0, 15)];

        if (ms < attackMs)
        {
            return ms / attackMs;
        }

        var sustain = Math.Clamp(Sustain, 0, 15) / 15.0;
        var decayMs = DecayMs[Math.Clamp(Decay, 0, 15)];
        var intoDecay = ms - attackMs;
        return sustain + (1 - sustain) * Math.Exp(-6.9 * intoDecay / decayMs);
    }

    internal (byte Ad, byte Sr) Pack()
    {
        var ad = (byte)((Math.Clamp(Attack, 0, 15) << 4) | Math.Clamp(Decay, 0, 15));
        var sr = (byte)((Math.Clamp(Sustain, 0, 15) << 4) | Math.Clamp(Release, 0, 15));
        return (ad, sr);
    }
}

/// <summary>Waveform select bits for a VOX2 voice — any voice, any wave.</summary>
[Flags]
public enum VoxWave
{
    Pulse = 1,
    Tri = 2,
    Saw = 4,
    Noise = 8
}

/// <summary>Filter mode bits; Low|High sums to a notch, exactly like the SID.</summary>
public enum VoxFilter
{
    Off = 0,
    Low = 1,
    Band = 2,
    High = 4,
    Notch = 5
}
