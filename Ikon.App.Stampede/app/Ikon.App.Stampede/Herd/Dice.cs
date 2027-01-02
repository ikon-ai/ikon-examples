/// <summary>Random numbers that come out the same for the same seed, so that a round can be played again in a test.</summary>
public struct Dice(uint seed)
{
    private uint _state = Stir(seed);

    // Seeds that are close to each other, such as 1, 2 and 3, must not begin with numbers that are close to each other
    private static uint Stir(uint seed)
    {
        var x = seed + 0x9E3779B9u;
        x = (x ^ (x >> 16)) * 0x85EBCA6Bu;
        x = (x ^ (x >> 13)) * 0xC2B2AE35u;
        x ^= x >> 16;
        return x == 0 ? 0x9E3779B9u : x;
    }

    public uint Next()
    {
        _state ^= _state << 13;
        _state ^= _state >> 17;
        _state ^= _state << 5;
        return _state;
    }

    /// <returns>From 0 up to 1, but never 1 itself.</returns>
    public float Roll() => (Next() >> 8) / 16777216f;

    public float Between(float from, float to) => from + (to - from) * Roll();

    /// <summary>Close to a bell curve around 0 with a spread of 1.</summary>
    public float Bell() => (Roll() + Roll() + Roll() + Roll() - 2f) * 1.7320508f;
}
