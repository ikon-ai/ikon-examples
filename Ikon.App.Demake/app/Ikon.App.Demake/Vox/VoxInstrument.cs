namespace Ikon.App.Demake;

/// <summary>
/// A tracker instrument: the register recipe a channel plays its notes with.
/// Everything here compiles down to per-frame VOX2 register writes — an
/// instrument is sugar, never a synth abstraction. Assign one in the tracker
/// header (`p1 = lead`) by preset name or `[inst name]` section.
/// </summary>
public sealed record VoxInstrument
{
    /// <summary>Waveform override; null keeps the channel's native wave.</summary>
    public VoxWave? Wave { get; init; }

    public Adsr Env { get; init; } = Adsr.Flat;

    /// <summary>Pulse width 1-254 (pulse channels only); 128 = square.</summary>
    public int Pw { get; init; } = 128;

    /// <summary>Pulse-width LFO depth (0-127) and rate in Hz.</summary>
    public int PwmDepth { get; init; }

    public double PwmRate { get; init; } = 1;

    /// <summary>Vibrato depth in cents and rate in Hz.</summary>
    public int VibCents { get; init; }

    public double VibRate { get; init; } = 5;

    /// <summary>Semitone offsets stepped one per frame — a chord shimmer from one voice.</summary>
    public int[] Arp { get; init; } = [];

    /// <summary>Channel volume register 0-255; the envelope shapes it in silicon.</summary>
    public int Vol { get; init; } = 255;

    // Placement is null when the song never mentions it, which is neither zero
    // nor full. An unplaced channel leaves the mixer alone, so whatever the
    // cart set still stands. Defaulting these to full send instead means every
    // channel a song forgets to name — the drum channel, most often, since
    // percussion needs no instrument definition — arrives at the effects board
    // soaking wet.

    /// <summary>Where this channel sits, -100 (hard left) to 100 (hard right).</summary>
    public int? Pan { get; init; }

    /// <summary>This channel's share of the reverb's return, 0-255.</summary>
    public int? Reverb { get; init; }

    /// <summary>This channel's share of the chorus's return, 0-255.</summary>
    public int? Chorus { get; init; }

    /// <summary>This channel's share of the global filter, 0-255.</summary>
    public int? Filter { get; init; }

    /// <summary>
    /// Cents between this voice's two oscillators. Zero runs one oscillator,
    /// which is what a chip voice has always been; anything else switches the
    /// second on and the pair beats. Five to twenty cents is width, and a
    /// hundred is a chord out of one channel.
    /// </summary>
    public int Detune { get; init; }

    /// <summary>
    /// This channel's own filter cutoff in Hz. Null leaves the voice reading
    /// the console-wide filter, which is what an instrument that says nothing
    /// about filtering has always done.
    /// </summary>
    public int? Cutoff { get; init; }

    /// <summary>Resonance 0-255 for this channel's own filter.</summary>
    public int Resonance { get; init; }

    /// <summary>Which output this channel's own filter takes.</summary>
    public VoxFilter FilterMode { get; init; } = VoxFilter.Low;

    /// <summary>
    /// Frames to trigger this instrument's notes before the row they are
    /// written on. Null derives it from the envelope, which is the whole point:
    /// the attack time is already in the register, so nobody should have to
    /// dial the offset in by hand.
    /// </summary>
    public int? Anticipate { get; init; }

    /// <summary>
    /// A note is heard not when it starts but when it reaches a usable share of
    /// its peak, so a slow attack has to BEGIN early to land on the beat. This
    /// is that share; truncating the frames it works out to is deliberate, so a
    /// derived offset is never longer than the lateness it corrects.
    /// </summary>
    private const double PerceptualOnset = 0.7;

    /// <summary>
    /// How far ahead of the song this instrument's channel runs, given how long
    /// a row lasts at the song's tempo.
    /// </summary>
    public int AnticipationFrames(int framesInRow)
    {
        if (Anticipate is { } written)
        {
            return Math.Clamp(written, 0, 60);
        }

        var frames = (int)(PerceptualOnset * Env.AttackMilliseconds * Demake64.TicksPerSecond / 1000.0);

        // Never a whole row: a channel running a full step ahead is not early,
        // it is playing the next chord against everyone else's current one.
        return Math.Min(frames, Math.Max(0, framesInRow - 1));
    }

    /// <summary>
    /// The built-in preset bank, per channel family. Zero-config `p1 = bass`
    /// works; an unknown name throws with the family's own preset list so the
    /// typo names its fix.
    /// </summary>
    public static VoxInstrument Preset(string name, int channel)
    {
        var family = channel <= 1 ? "pulse" : channel == 2 ? "tri" : channel == 3 ? "saw" : "noi";

        var preset = (family, name) switch
        {
            ("pulse", "lead") => new VoxInstrument { Pw = 96, PwmDepth = 20, PwmRate = 0.8, VibCents = 12, VibRate = 5.5, Env = new Adsr(0, 4, 9, 3), Vol = 220 },
            ("pulse", "pluck") => new VoxInstrument { Pw = 64, Env = new Adsr(0, 6, 4, 3), Vol = 230 },
            ("pulse", "hollow") => new VoxInstrument { Pw = 32, Env = new Adsr(0, 3, 10, 4), Vol = 210 },
            ("pulse", "bass") => new VoxInstrument { Pw = 128, Env = new Adsr(0, 5, 7, 2), Vol = 245 },
            ("pulse", "arpmajor") => new VoxInstrument { Pw = 96, Arp = [0, 4, 7], Env = new Adsr(0, 5, 8, 2), Vol = 220 },
            ("pulse", "arpminor") => new VoxInstrument { Pw = 96, Arp = [0, 3, 7], Env = new Adsr(0, 5, 8, 2), Vol = 220 },

            // The airy lead. Every part of it is doing one job: the detuned
            // pair gives the slow beat that reads as width, a soft attack and
            // long release stop it sounding struck, the wide slow PWM keeps
            // the timbre moving so a sustained note never sits still, the
            // vibrato is under the rate you can count, and it places itself
            // wet and slightly left with the plate carrying the tail. It is
            // quieter than the other leads on purpose — the space around it
            // is the effect, and level would only push it into the saturators.
            ("pulse", "airy") => new VoxInstrument
            {
                Pw = 128,
                PwmDepth = 46,
                PwmRate = 0.32,
                VibCents = 7,
                VibRate = 4.4,
                Detune = 11,
                Env = new Adsr(4, 5, 12, 9),
                Vol = 195,
                Pan = -10,
                Reverb = 195,
                Chorus = 215
            },
            ("tri", "organ") => new VoxInstrument { Env = new Adsr(1, 0, 15, 4), Vol = 200 },
            ("tri", "softbass") => new VoxInstrument { Env = new Adsr(0, 6, 9, 3), Vol = 235 },
            ("tri", "flute") => new VoxInstrument { Env = new Adsr(6, 3, 12, 5), VibCents = 10, Vol = 190 },
            ("saw", "bass") => new VoxInstrument { Env = new Adsr(0, 6, 5, 2), Vol = 245 },
            ("saw", "brass") => new VoxInstrument { Env = new Adsr(3, 4, 11, 4), Vol = 220 },
            ("saw", "acid") => new VoxInstrument { Env = new Adsr(0, 7, 6, 3), Vol = 235 },

            // The same idea on a saw: more harmonics for the chorus to comb,
            // so it sits behind the pulse version rather than competing.
            ("saw", "airy") => new VoxInstrument
            {
                VibCents = 6,
                VibRate = 3.8,
                Detune = 15,
                Env = new Adsr(6, 6, 12, 10),
                Vol = 175,
                Pan = 22,
                Reverb = 220,
                Chorus = 230
            },
            _ => null
        };

        if (preset == null)
        {
            var known = family switch
            {
                "pulse" => "lead airy pluck hollow bass arpmajor arpminor",
                "tri" => "organ softbass flute",
                "saw" => "bass brass acid airy",
                _ => "(none — the noise channel speaks drums)"
            };

            throw new ArgumentException($"Unknown {family} instrument \"{name}\" — presets: {known}");
        }

        return preset;
    }

    /// <summary>
    /// The sound each channel had before instruments existed — the hardware
    /// envelope equivalents of the old server-side volume formulas.
    /// </summary>
    public static VoxInstrument ChannelDefault(int channel) => channel switch
    {
        0 => new VoxInstrument { Pw = 64, Env = new Adsr(0, 4, 8, 1), Vol = 160 },
        1 => new VoxInstrument { Pw = 192, Env = new Adsr(0, 4, 8, 1), Vol = 160 },
        2 => new VoxInstrument { Env = new Adsr(0, 0, 15, 1), Vol = 130 },
        3 => new VoxInstrument { Env = new Adsr(0, 8, 0, 1), Vol = 190 },
        _ => new VoxInstrument()
    };
}
