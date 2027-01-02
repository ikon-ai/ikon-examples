namespace Ikon.App.Demake;

/// <summary>
/// The EFX board's reverb program: twenty-eight registers with the tank
/// itself on the pins. Eight of them are the delay lines' own lengths, four
/// are the input diffusers, four are the tank's feedback and diffusion — so a
/// program is not a preset with a few knobs behind it, it is the network.
///
/// The factory programs below are the sane path. Everything else is fair
/// game: nothing documents what happens when one line runs at three
/// milliseconds beside a neighbour at a hundred and fifty, and finding out is
/// the point. Values are never validated, only bounded by physics — every
/// feedback path in the silicon saturates, so a runaway howls instead of
/// tearing the speaker off the board.
/// </summary>
public readonly record struct VoxReverbProgram(
    byte InputDiffuse1,
    byte InputDiffuse2,
    byte InputDiffuse3,
    byte InputDiffuse4,
    byte Line1,
    byte Line2,
    byte Line3,
    byte Line4,
    byte Line5,
    byte Line6,
    byte Line7,
    byte Line8,
    byte DampLeft,
    byte DampRight,
    byte BassMultiplier,
    byte FeedbackLeft,
    byte FeedbackRight,
    byte TankDiffuse1,
    byte TankDiffuse2,
    byte PreDelay,
    byte EchoFeedback,
    byte CrossFeed,
    byte EchoLevel,
    byte Bandwidth,
    byte ModDepth,
    byte ModRate,
    byte Width,
    byte Level)
{
    /// <summary>Registers in one block — the form the datasheet prints and the wire carries.</summary>
    public static VoxReverbProgram FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Iris.ReverbProgramBytes)
        {
            throw new ArgumentException($"a reverb program is {Iris.ReverbProgramBytes} registers, got {bytes.Length}", nameof(bytes));
        }

        return new VoxReverbProgram(
            bytes[0], bytes[1], bytes[2], bytes[3],
            bytes[4], bytes[5], bytes[6], bytes[7], bytes[8], bytes[9], bytes[10], bytes[11],
            bytes[12], bytes[13], bytes[14],
            bytes[15], bytes[16], bytes[17], bytes[18],
            bytes[19], bytes[20], bytes[21], bytes[22],
            bytes[23], bytes[24], bytes[25], bytes[26], bytes[27]);
    }

    public void Pack(Span<byte> destination)
    {
        destination[0] = InputDiffuse1;
        destination[1] = InputDiffuse2;
        destination[2] = InputDiffuse3;
        destination[3] = InputDiffuse4;
        destination[4] = Line1;
        destination[5] = Line2;
        destination[6] = Line3;
        destination[7] = Line4;
        destination[8] = Line5;
        destination[9] = Line6;
        destination[10] = Line7;
        destination[11] = Line8;
        destination[12] = DampLeft;
        destination[13] = DampRight;
        destination[14] = BassMultiplier;
        destination[15] = FeedbackLeft;
        destination[16] = FeedbackRight;
        destination[17] = TankDiffuse1;
        destination[18] = TankDiffuse2;
        destination[19] = PreDelay;
        destination[20] = EchoFeedback;
        destination[21] = CrossFeed;
        destination[22] = EchoLevel;
        destination[23] = Bandwidth;
        destination[24] = ModDepth;
        destination[25] = ModRate;
        destination[26] = Width;
        destination[27] = Level;
    }
}

/// <summary>
/// The chorus program. The first five registers are the EMU8000's own chorus
/// words, named after them, because those five fields are exactly a modulated
/// delay line and there was nothing to improve. The last three are this
/// board's: how many taps, how much goes on to the reverb, and how loud.
/// </summary>
public readonly record struct VoxChorusProgram(
    byte Delay,
    byte LfoDepth,
    byte LfoFreq,
    byte Feedback,
    byte DelayOffset,
    byte Voices,
    byte ToReverb,
    byte Level)
{
    public static VoxChorusProgram FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Iris.ChorusProgramBytes)
        {
            throw new ArgumentException($"a chorus program is {Iris.ChorusProgramBytes} registers, got {bytes.Length}", nameof(bytes));
        }

        return new VoxChorusProgram(bytes[0], bytes[1], bytes[2], bytes[3], bytes[4], bytes[5], bytes[6], bytes[7]);
    }

    public void Pack(Span<byte> destination)
    {
        destination[0] = Delay;
        destination[1] = LfoDepth;
        destination[2] = LfoFreq;
        destination[3] = Feedback;
        destination[4] = DelayOffset;
        destination[5] = Voices;
        destination[6] = ToReverb;
        destination[7] = Level;
    }
}

/// <summary>
/// The factory reverb programs, carrying the AWE32's own names. Take one as
/// it is, bend one register with a <c>with</c> expression, or write your own
/// twenty-eight bytes and see what the tank does with them.
/// </summary>
public static class VoxReverb
{
    public static readonly VoxReverbProgram Room1 = VoxReverbProgram.FromBytes(
        [203, 203, 203, 203, 53, 163, 110, 153, 70, 160, 133, 143, 93, 96, 109, 102, 102, 229, 163, 2, 0, 0, 0, 200, 32, 104, 115, 144]);

    public static readonly VoxReverbProgram Room2 = VoxReverbProgram.FromBytes(
        [209, 209, 209, 209, 75, 185, 132, 174, 92, 182, 155, 165, 102, 105, 109, 105, 105, 229, 163, 4, 0, 0, 0, 192, 42, 96, 128, 150]);

    public static readonly VoxReverbProgram Room3 = VoxReverbProgram.FromBytes(
        [216, 216, 216, 216, 96, 206, 153, 195, 113, 203, 176, 186, 111, 115, 117, 112, 112, 229, 163, 7, 0, 0, 0, 182, 53, 86, 134, 153]);

    public static readonly VoxReverbProgram Hall1 = VoxReverbProgram.FromBytes(
        [170, 170, 170, 170, 127, 237, 184, 226, 144, 233, 207, 217, 133, 137, 136, 128, 128, 235, 180, 12, 0, 0, 0, 159, 85, 60, 147, 162]);

    /// <summary>Four and a half seconds of dark, wide room — the program the tank exists for.</summary>
    public static readonly VoxReverbProgram Hall2 = VoxReverbProgram.FromBytes(
        [154, 154, 154, 154, 141, 251, 198, 241, 159, 248, 221, 231, 150, 154, 146, 148, 148, 235, 180, 21, 0, 0, 0, 140, 106, 40, 159, 170]);

    /// <summary>Bright, dense and bass-light: short lines, high diffusion, no pre-delay.</summary>
    public static readonly VoxReverbProgram Plate = VoxReverbProgram.FromBytes(
        [242, 242, 242, 242, 91, 201, 148, 190, 108, 197, 171, 181, 62, 65, 73, 150, 150, 248, 203, 0, 0, 0, 0, 237, 64, 140, 198, 162]);

    /// <summary>Discrete repeats out of the echo line, with a small tank behind them.</summary>
    public static readonly VoxReverbProgram Delay = VoxReverbProgram.FromBytes(
        [180, 180, 180, 180, 71, 181, 128, 171, 89, 178, 151, 161, 108, 111, 109, 120, 120, 212, 147, 153, 136, 0, 217, 172, 42, 81, 115, 179]);

    /// <summary>The same echo line with its regeneration crossed over: repeats alternate channels.</summary>
    public static readonly VoxReverbProgram PanningDelay = VoxReverbProgram.FromBytes(
        [180, 180, 180, 180, 71, 181, 128, 171, 89, 178, 151, 161, 108, 111, 109, 120, 120, 212, 147, 191, 147, 255, 230, 172, 42, 81, 255, 179]);
}

/// <summary>
/// The factory chorus programs, also carrying the AWE32's names. Feedback's
/// top bit inverts: that one bit is the whole difference between a flanger
/// and a resonator, and it is why <see cref="Flanger"/> sounds like one.
/// </summary>
public static class VoxChorus
{
    public static readonly VoxChorusProgram Chorus1 = VoxChorusProgram.FromBytes([120, 46, 119, 0, 128, 0x02, 26, 153]);

    public static readonly VoxChorusProgram Chorus2 = VoxChorusProgram.FromBytes([123, 66, 131, 0, 150, 0x12, 41, 162]);

    public static readonly VoxChorusProgram Chorus3 = VoxChorusProgram.FromBytes([139, 92, 144, 0, 190, 0x13, 51, 162]);

    public static readonly VoxChorusProgram Chorus4 = VoxChorusProgram.FromBytes([153, 122, 102, 0, 255, 0x14, 61, 162]);

    public static readonly VoxChorusProgram Feedback = VoxChorusProgram.FromBytes([123, 71, 129, 72, 136, 0x12, 41, 153]);

    public static readonly VoxChorusProgram Flanger = VoxChorusProgram.FromBytes([42, 217, 91, 228, 40, 0x11, 0, 195]);

    public static readonly VoxChorusProgram ShortDelay = VoxChorusProgram.FromBytes([241, 0, 0, 0, 0, 0x01, 0, 187]);

    public static readonly VoxChorusProgram ShortDelayFeedback = VoxChorusProgram.FromBytes([241, 0, 0, 81, 0, 0x01, 31, 187]);
}
