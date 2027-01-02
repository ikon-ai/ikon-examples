namespace Ikon.App.Demake;

/// <summary>
/// Q16.16 fixed point — the only arithmetic a surface program is allowed to evaluate in.
///
/// The reason is parity, not nostalgia, though it happens to be what a 1985
/// texture ALU would have used. The same material has to weave the same bytes
/// in three places at least: Rust silicon, this preview, and the art pipeline —
/// and if shade mode happens, on a GPU as well. Floating point does not promise
/// that; vendors differ in the last bit and `libm` differs from .NET. Integer
/// arithmetic promises it absolutely, on every one of those targets.
///
/// So floats are allowed exactly at the authoring boundary, where a listing is
/// read and immediately quantised, and nowhere after it.
/// </summary>
public static class Fx
{
    /// <summary>1.0.</summary>
    public const int One = 1 << 16;

    public const int Half = One / 2;

    public static int From(double value) => (int)Math.Round(value * One);

    public static double To(int value) => value / (double)One;

    public static int Mul(int a, int b) => (int)(((long)a * b) >> 16);

    public static int Div(int a, int b) => b == 0 ? 0 : (int)(((long)a << 16) / b);

    public static int Clamp01(int a) => a < 0 ? 0 : a > One ? One : a;

    /// <summary>Integer part, rounding toward negative infinity — a lattice index.</summary>
    public static int Floor(int a) => a >> 16;

    /// <summary>Fractional part, always positive, which is what a lattice offset needs.</summary>
    public static int Frac(int a) => a & 0xFFFF;

    public static int Lerp(int a, int b, int t) => a + Mul(b - a, t);

    /// <summary>The 6t⁵-15t⁴+10t³ ease every lattice noise interpolates with.</summary>
    public static int Smooth(int t)
    {
        var t2 = Mul(t, t);
        var t3 = Mul(t2, t);
        return Mul(t3, One * 10 - Mul(t, One * 15 - Mul(t, One * 6)));
    }

    /// <summary>
    /// Sine of a phase in TURNS rather than radians, so the caller never needs
    /// pi. A parabola refined once — accurate to about two parts in a thousand,
    /// which is far finer than a fifteen-colour ramp can show, and it is pure
    /// integer work with no table to keep in step between three languages.
    /// </summary>
    public static int SinTurns(int turns)
    {
        // Fold into -0.5 .. 0.5 turns.
        var t = Frac(turns);

        if (t >= Half)
        {
            t -= One;
        }

        var abs = t < 0 ? -t : t;
        var q = Mul(t * 8, One - abs * 2);
        var qAbs = q < 0 ? -q : q;

        // 0.775q + 0.225q|q| — the correction that takes the parabola from six
        // percent error to a fifth of one.
        return Mul(q, 50790) + Mul(Mul(q, qAbs), 14746);
    }

    /// <summary>Square root of a Q16.16 value, bit by bit so every target agrees.</summary>
    public static int Sqrt(int value)
    {
        if (value <= 0)
        {
            return 0;
        }

        var n = (ulong)value << 16;
        ulong root = 0;
        var bit = 1UL << 62;

        while (bit > n)
        {
            bit >>= 2;
        }

        while (bit != 0)
        {
            if (n >= root + bit)
            {
                n -= root + bit;
                root = (root >> 1) + bit;
            }
            else
            {
                root >>= 1;
            }

            bit >>= 2;
        }

        return (int)root;
    }
}
