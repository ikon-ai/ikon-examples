public enum Phase
{
    Play,
    Won,
    Lost,
}

/// <summary>What a scan or a code did.</summary>
public enum Outcome
{
    /// <summary>Nothing: the game is over, the thing is already done, or there is nothing to scan now.</summary>
    Ignored,

    /// <summary>The next thing of a wiring, with more to come.</summary>
    Right,

    /// <summary>The wrong thing or the wrong digits. It has cost time.</summary>
    Wrong,

    /// <summary>The thing the keypad is on.</summary>
    Opened,

    /// <summary>A lock is open, and another one waits.</summary>
    Solved,

    /// <summary>The last lock is open.</summary>
    Won,
}

/// <summary>
/// One game: the clock, which lock is open, and what counts as solved. It has no clock of its own: whoever runs it says how much time has passed.
/// Not safe for two threads at once.
/// </summary>
public sealed class Game(IReadOnlyList<Thing> things, Chain chain)
{
    /// <summary>The numbers to tune.</summary>
    public static class Feel
    {
        public const double Seconds = 480;
        public const double WrongCost = 20;
        public const double HintCost = 30;

        /// <summary>The voice says so once when this little is left.</summary>
        public const double LowAt = 60;

        public const int HintsPerLock = 2;
    }

    private readonly List<string> _told = [];
    private readonly List<Thing> _ruledOut = [];
    private readonly List<Thing?> _opened = [];
    private int _wired;
    private bool _isLowSaid;

    public IReadOnlyList<Thing> Things => things;

    public Chain Chain => chain;

    /// <summary>How many locks are open.</summary>
    public int At { get; private set; }

    public double Left { get; private set; } = Feel.Seconds;

    public Phase Phase { get; private set; }

    public int Mistakes { get; private set; }

    public int Hints { get; private set; }

    public bool IsKeypadOpen { get; private set; }

    public PuzzleLock? Current => Phase == Phase.Play ? chain.Locks[At] : null;

    /// <summary>The things of the wiring that have been scanned in the right order so far.</summary>
    public IReadOnlyList<Thing> Wired => Current is OrderLock order ? [.. order.Order.Take(_wired)] : [];

    /// <summary>The things whose lock is open: where the fuse, the keypad and the breaker were. They stay marked.</summary>
    public IReadOnlyList<Thing> Opened => [.. _opened.OfType<Thing>(), .. Current is CodeLock { At: var at } && IsKeypadOpen ? [at] : Array.Empty<Thing>()];

    /// <summary>What hints have given away about the lock that is open now. Everybody gets these.</summary>
    public IReadOnlyList<string> Told => _told;

    public int HintsLeft => Current == null ? 0 : Feel.HintsPerLock - _told.Count;

    /// <summary>Lets time pass.</summary>
    /// <returns>Whether a minute is left now and nobody has been told yet.</returns>
    public bool Advance(double seconds)
    {
        if (Phase != Phase.Play || seconds <= 0)
        {
            return false;
        }

        Spend(seconds);

        if (Phase == Phase.Play && Left <= Feel.LowAt && !_isLowSaid)
        {
            _isLowSaid = true;
            return true;
        }

        return false;
    }

    /// <summary>Somebody points at a thing in the room.</summary>
    public Outcome Scan(int thingId)
    {
        if (things.FirstOrDefault(t => t.Id == thingId) is not { } thing)
        {
            return Outcome.Ignored;
        }

        switch (Current)
        {
            case FindLock find:
                return thing == find.Target ? Open() : Miss();

            case CodeLock code when !IsKeypadOpen:
                if (thing != code.At)
                {
                    return Miss();
                }

                IsKeypadOpen = true;
                return Outcome.Opened;

            case OrderLock order:
                if (order.Order.Take(_wired).Contains(thing))
                {
                    return Outcome.Ignored;
                }

                if (thing != order.Order[_wired])
                {
                    // A wrong wire shorts the ones before it
                    _wired = 0;
                    return Miss();
                }

                _wired++;
                return _wired == order.Order.Count ? Open() : Outcome.Right;

            default:
                return Outcome.Ignored;
        }
    }

    /// <summary>Somebody enters digits on the keypad.</summary>
    public Outcome Enter(IReadOnlyList<int> digits)
    {
        if (Current is not CodeLock code || !IsKeypadOpen || digits.Count != CodeLock.Digits)
        {
            return Outcome.Ignored;
        }

        return digits.SequenceEqual(code.Code) ? Open() : Miss();
    }

    /// <summary>Why no hint is to be had now, or null.</summary>
    public string? WhyNotHint => Current == null ? "There is nothing to hint at." : HintsLeft <= 0 ? "That was the last hint for this lock." : Left <= Feel.HintCost ? "A hint costs more time than you have." : null;

    /// <summary>Gives away one thing about the open lock, for time. The hint is made here, never by a model.</summary>
    /// <returns>The hint, or null when there is none to be had.</returns>
    public string? Hint()
    {
        if (WhyNotHint != null)
        {
            return null;
        }

        var hint = Current switch
        {
            FindLock find => RuleOut(find),
            CodeLock code => $"The {(_told.Count == 0 ? "first" : "last")} digit is {code.Code[_told.Count == 0 ? 0 : CodeLock.Digits - 1]}.",
            OrderLock order => $"Next comes the {order.Order[_wired].Label}.",
            _ => null,
        };

        if (hint == null)
        {
            return null;
        }

        _told.Add(hint);
        Hints++;
        Spend(Feel.HintCost);
        return hint;
    }

    /// <summary>
    /// Who sees which clue of the open lock. With several people every clue is held by exactly one of them, so they have to tell each other. What a hint gave away goes to everybody.
    /// </summary>
    /// <param name="people">Everybody in the room, always in the same order.</param>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Deal(IReadOnlyList<string> people)
    {
        var hands = people.Distinct(StringComparer.Ordinal).ToDictionary(p => p, _ => new List<string>(), StringComparer.Ordinal);
        var order = hands.Keys.ToList();

        if (Current is { } current && order.Count > 0)
        {
            foreach (var (text, i) in current.Texts.Select((t, i) => (t, i)))
            {
                // The lock's number shifts the deal, so that it is not always the same person who holds the most
                hands[order[(i + At) % order.Count]].Add(text);
            }
        }

        return hands.ToDictionary(h => h.Key, h => (IReadOnlyList<string>)[.. h.Value, .. _told], StringComparer.Ordinal);
    }

    private string? RuleOut(FindLock find)
    {
        // The wrong thing that the most clues are true of is the one people are most likely looking at
        var wrong = things.Where(t => t != find.Target && !_ruledOut.Contains(t)).OrderByDescending(t => find.Clues.Count(c => c.Fits(t))).ThenBy(t => t.Id).FirstOrDefault();

        if (wrong == null)
        {
            return null;
        }

        _ruledOut.Add(wrong);
        return $"It is not the {wrong.Label}.";
    }

    private Outcome Open()
    {
        _opened.Add(chain.Locks[At] switch { FindLock find => find.Target, CodeLock code => code.At, _ => null });
        At++;
        _told.Clear();
        _ruledOut.Clear();
        _wired = 0;
        IsKeypadOpen = false;

        if (At < chain.Locks.Count)
        {
            return Outcome.Solved;
        }

        Phase = Phase.Won;
        return Outcome.Won;
    }

    private Outcome Miss()
    {
        Mistakes++;
        Spend(Feel.WrongCost);
        return Outcome.Wrong;
    }

    private void Spend(double seconds)
    {
        Left = Math.Max(0, Left - seconds);

        if (Left <= 0)
        {
            Phase = Phase.Lost;
        }
    }
}
