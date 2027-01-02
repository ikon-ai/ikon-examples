/// <summary>
/// Chance that can be repeated. A draw depends only on what it is for: a season, a day, an hour, a person.
/// So a change to the business never moves the draws of anything else, and two versions meet the same people.
/// </summary>
public static class Chance
{
    private const ulong Golden = 0x9E3779B97F4A7C15;

    public static ulong Mix(ulong value)
    {
        value += Golden;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
        return value ^ (value >> 31);
    }

    public static ulong Mix(ulong seed, int what) => Mix(seed ^ Mix((ulong)(uint)what * Golden));

    /// <summary>One draw of a person or a day, 0 up to but not including 1.</summary>
    public static double Unit(ulong seed, int what) => (Mix(seed + (ulong)(uint)what * Golden) >> 11) * (1.0 / (1ul << 53));

    /// <summary>Exponential with the mean 1.</summary>
    public static double Exponential(ulong seed, int what) => -Math.Log(1 - Unit(seed, what));

    public static double Normal(ulong seed, int what) => Math.Sqrt(2 * Exponential(seed, what)) * Math.Cos(2 * Math.PI * Unit(seed, what + 1));
}
