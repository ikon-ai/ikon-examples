/// <summary>What one person does, as it arrives. Inputs come early and are kept for their step, or come late and are used at once.</summary>
public sealed class Reins
{
    // Inputs for further ahead than this can't be right
    private const int FarthestAhead = 90;

    // How long the last input counts when nothing arrives any more
    private const int Patience = 45;

    /// <summary>Steps without touching anything until somebody counts as away.</summary>
    public const int AwayAfter = 20 * Mover.Rate;

    private const int Size = 3;

    private readonly SortedDictionary<int, Hands> _coming = [];
    private Hands _held;
    private int _heardAt;
    private int _touchedAt;
    private double _early;

    /// <summary>How many steps too early the inputs arrive, for the browser to time them by.</summary>
    public sbyte Early => (sbyte)Math.Clamp(Math.Round(_early), -100, 100);

    public bool IsAway(int step) => step - _touchedAt > AwayAfter;

    public void Come(int step) => (_heardAt, _touchedAt) = (step, step);

    /// <param name="step">The step of the last input.</param>
    /// <param name="inputs">Three bytes for each step, the oldest first.</param>
    /// <param name="now">The step the arena is at.</param>
    public void Hear(int step, ReadOnlySpan<byte> inputs, int now)
    {
        var count = inputs.Length / Size;

        if (count == 0 || inputs.Length % Size != 0 || count > 60 || step > now + FarthestAhead || step < 0)
        {
            return;
        }

        _heardAt = now;
        _touchedAt = inputs.ContainsAnyExcept((byte)0) ? now : _touchedAt;
        _early += (step - now - _early) * 0.2;

        for (var i = 0; i < count; i++)
        {
            var at = step - count + 1 + i;

            if (at > now)
            {
                _coming[at] = Read(inputs[(i * Size)..]);
            }
            else if (i == count - 1)
            {
                // All of it is late, so the newest counts now
                _coming.TryAdd(now + 1, Read(inputs[(i * Size)..]));
            }
        }
    }

    /// <returns>What the person does in a step.</returns>
    public Hands Take(int step)
    {
        while (_coming.Count > 0 && _coming.First() is var first && first.Key <= step)
        {
            _held = first.Value;
            _coming.Remove(first.Key);
        }

        if (step - _heardAt > Patience)
        {
            _held = default;
        }

        return _held;
    }

    private static Hands Read(ReadOnlySpan<byte> three) => new(Math.Clamp((sbyte)three[0] / 100.0, -1, 1), Math.Clamp((sbyte)three[1] / 100.0, -1, 1), (Buttons)(three[2] & 7));
}
