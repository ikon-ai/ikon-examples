/// <summary>What one driver does, as it arrives. Inputs come early and are kept for their step, or come late and are used at once.</summary>
public sealed class Wheel
{
    // Inputs for further ahead than this can't be right
    private const int FarthestAhead = 90;

    // How long the last input counts when nothing arrives any more
    private const int Patience = 150;

    private readonly SortedDictionary<int, (int Hand, int Flags)> _coming = [];
    private int _heardAt;
    private double _early;

    /// <summary>The driver has touched the wheel or a pedal. Until then, and after a long silence, the computer drives.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>How many steps too early the inputs arrive, for the browser to time them by.</summary>
    public sbyte Early => (sbyte)Math.Clamp(Math.Round(_early), -100, 100);

    /// <param name="step">The step of the last input, or 0 for one that counts at once.</param>
    /// <param name="inputs">Two bytes for each step, the oldest first.</param>
    /// <param name="now">The step the race is at.</param>
    public void Hear(int step, ReadOnlySpan<byte> inputs, int now)
    {
        var count = inputs.Length / 2;

        if (count == 0 || inputs.Length % 2 != 0 || count > 60 || step > now + FarthestAhead || step < 0)
        {
            return;
        }

        _heardAt = now;
        IsHeld |= inputs.ContainsAnyExcept((byte)0);

        if (step == 0)
        {
            _coming[now + 1] = Read(inputs[^2..]);
            return;
        }

        _early += (step - now - _early) * 0.2;

        for (var i = 0; i < count; i++)
        {
            var at = step - count + 1 + i;

            if (at > now)
            {
                _coming[at] = Read(inputs[(i * 2)..]);
            }
            else if (i == count - 1)
            {
                // All of it is late, so the newest counts now
                _coming.TryAdd(now + 1, Read(inputs[(i * 2)..]));
            }
        }
    }

    /// <returns>What the driver does in a step, or null when nothing new has come for it.</returns>
    public (int Hand, int Flags)? Take(int step)
    {
        if (step - _heardAt > Patience)
        {
            IsHeld = false;
        }

        (int, int)? found = null;

        while (_coming.Count > 0 && _coming.First() is var first && first.Key <= step)
        {
            found = first.Value;
            _coming.Remove(first.Key);
        }

        return found;
    }

    private static (int, int) Read(ReadOnlySpan<byte> two) => (Math.Clamp((int)(sbyte)two[0], -100, 100), two[1] & 15);
}
