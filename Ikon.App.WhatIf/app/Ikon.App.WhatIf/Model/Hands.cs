/// <summary>A slider that somebody holds.</summary>
/// <param name="Person">The client that holds it.</param>
/// <param name="Reach">How far the slider went when it was taken. It stays so until it is let go, or the scale would move under the finger.</param>
/// <param name="Heavy">The cards that stood first when it was taken. A card that moved to another place would drop the finger.</param>
public sealed record Held(Dial Dial, int Person, DateTimeOffset At, (double Least, double Most, double Step) Reach, IReadOnlyList<Dial> Heavy)
{
    /// <summary>A drag is one step for the undo button while its moves come this close after each other.</summary>
    private static readonly TimeSpan SameDrag = TimeSpan.FromSeconds(1.5);

    /// <summary>The next move of a slider.</summary>
    /// <returns>With whether it belongs to the same step.</returns>
    public static (Held Now, bool IsSameStep) Move(Held? before, Dial dial, int person, DateTimeOffset at, Business business, IReadOnlyList<Dial> heavy)
    {
        if (before == null || before.Dial != dial || before.Person != person)
        {
            return (new Held(dial, person, at, Ideas.Reach(dial, business), heavy), false);
        }

        return (before with { At = at }, at - before.At < SameDrag);
    }
}

/// <summary>Who has left, and which colour everybody's hand has.</summary>
public sealed class Hands
{
    public const int Colours = 6;

    private readonly Lock _gate = new();
    private readonly Dictionary<int, int> _colours = [];
    private readonly HashSet<int> _gone = [];

    public void Come(int person)
    {
        lock (_gate)
        {
            _gone.Remove(person);
        }
    }

    public void Leave(int person)
    {
        lock (_gate)
        {
            _gone.Add(person);
            _colours.Remove(person);
        }
    }

    /// <summary>False once somebody left. Work they had started and messages that arrive late are dropped then.</summary>
    public bool IsHere(int person)
    {
        lock (_gate)
        {
            return !_gone.Contains(person);
        }
    }

    /// <returns>A colour that nobody else has, while there are enough.</returns>
    public int ColourOf(int person)
    {
        lock (_gate)
        {
            if (_colours.TryGetValue(person, out var colour) || _gone.Contains(person))
            {
                return colour;
            }

            return _colours[person] = Enumerable.Range(0, Colours).FirstOrDefault(c => !_colours.ContainsValue(c));
        }
    }
}
