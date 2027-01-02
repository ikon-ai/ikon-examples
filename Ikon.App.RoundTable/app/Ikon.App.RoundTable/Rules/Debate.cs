public enum Phase
{
    /// <summary>Each adviser says where they stand, in the order of the table's opening. It lasts until all five have spoken.</summary>
    Opening,

    /// <summary>They answer each other, and the rules choose who speaks.</summary>
    Arguing,

    Closed,
}

/// <summary>One thing that was said at the table.</summary>
/// <param name="Who">The adviser, or null for the person whose decision it is.</param>
/// <param name="To">The adviser this turn had to answer by name, if any.</param>
/// <param name="Asks">The adviser this turn puts a question to, who then gets to reply.</param>
/// <param name="Stance">Where the speaker stood after it. Zero for the person.</param>
/// <param name="IsStock">One of the table's own lines, said when no written one could be used.</param>
/// <param name="IsCut">The person cut in before it was over.</param>
public sealed record Said(int Number, Seat? Who, string Words, Seat? To, Seat? Asks, int Stance, bool IsStock, bool IsCut = false);

/// <summary>An adviser changed their mind.</summary>
/// <param name="Turn">The number of the turn in which they said so.</param>
/// <param name="By">The key of the adviser whose point moved them, or <see cref="Table.You"/>.</param>
public sealed record Move(int Turn, Seat Who, int From, int To, string By);

/// <summary>
/// One decision before the table: who speaks next, whom they must answer, whether a change of mind counts, and when it is over.
/// It knows nothing of screens, voices or AI. Whoever uses it from several threads holds a lock.
/// </summary>
public sealed class Debate
{
    /// <summary>Turns of arguing after the opening, when the person says nothing.</summary>
    public const int ArguingTurns = 8;

    /// <summary>Every time the person cuts in, the table gets this many turns more to deal with it.</summary>
    public const int TurnsForAWord = 2;

    public const int MostArguingTurns = 16;

    /// <summary>How often the person may cut in.</summary>
    public const int MostWords = 8;

    /// <summary>No debate starts another turn after this.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(6);

    /// <summary>The table has settled when this many turns in a row moved nobody.</summary>
    public const int SettledAfter = 4;

    /// <summary>They argue at least this long before the table may be called settled.</summary>
    public const int LeastArguingTurns = 5;

    private readonly List<Said> _record = [];
    private readonly List<Move> _moves = [];
    private readonly int[] _stances;
    private readonly int[] _opened;
    private readonly int _seed;

    /// <param name="opening">Where each adviser stands at the start, by seat. It is brought to a real split first.</param>
    public Debate(string decision, string proposal, IReadOnlyList<int> opening, int seed)
    {
        Decision = decision;
        Proposal = proposal;
        _seed = seed;
        _opened = Tally.Split(opening);
        _stances = [.. _opened];
        OpeningOrder = Tally.OpeningOrder(_opened, seed);
    }

    public string Decision { get; }

    /// <summary>The decision as something the table can be for or against.</summary>
    public string Proposal { get; }

    public Phase Phase { get; private set; } = Phase.Opening;

    public IReadOnlyList<Seat> OpeningOrder { get; }

    public IReadOnlyList<Said> Record => _record;

    public IReadOnlyList<Move> Moves => _moves;

    public IReadOnlyList<int> Stances => _stances;

    public IReadOnlyList<int> Opened => _opened;

    /// <summary>Grows with everything that is said. What was written for an earlier version is about a table that has moved on.</summary>
    public int Version => _record.Count;

    public int Turns => _record.Count(s => s.Who != null);

    /// <summary>Turns since everybody has opened.</summary>
    public int ArguingSoFar { get; private set; }

    public int Words => _record.Count(s => s.Who == null);

    /// <summary>The person has said something that no adviser has answered yet.</summary>
    public bool IsPersonWaiting => _record.Count > 0 && _record[^1].Who == null;

    /// <summary>The adviser whom the person last named, when that adviser has not spoken since.</summary>
    public Seat? Owed
    {
        get
        {
            var at = _record.FindLastIndex(s => s.Who == null);
            return at >= 0 && Table.Find(_record[at].Words) is { } named && !_record.Skip(at + 1).Any(s => s.Who == named) ? named : null;
        }
    }

    /// <summary>Whether the next turn of this adviser is an answer to the person.</summary>
    public bool AnswersPerson(Seat seat) => Owed == seat || IsPersonWaiting && Owed == null;

    /// <summary>How many turns of arguing this debate gets.</summary>
    public int Budget => Math.Min(MostArguingTurns, ArguingTurns + TurnsForAWord * Words);

    private Said? LastTurn => _record.LastOrDefault(s => s.Who != null);

    public int TurnsOf(Seat seat) => _record.Count(s => s.Who == seat);

    /// <summary>Who speaks next.</summary>
    public Seat Next()
    {
        if (Phase == Phase.Closed)
        {
            throw new InvalidOperationException("The debate is closed");
        }

        return Next(Owed, IsPersonWaiting, Version);
    }

    /// <summary>Who would answer the person if they said this now. It is the adviser that <see cref="Next"/> gives once <see cref="Hear"/> has taken the words.</summary>
    public Seat WouldAnswer(string words)
    {
        if (Phase == Phase.Closed)
        {
            throw new InvalidOperationException("The debate is closed");
        }

        return Next(Table.Find(words), true, Version + 1);
    }

    private Seat Next(Seat? owed, bool isPersonWaiting, int version)
    {
        // Whoever the person names answers them at once, also when it is the adviser they cut short, and also while the table still opens
        if (owed is { } named)
        {
            return named;
        }

        if (Phase == Phase.Opening)
        {
            return OpeningOrder.First(s => TurnsOf(s) == 0);
        }

        var last = LastTurn!;

        if (isPersonWaiting)
        {
            return Fairest(last.Who!.Value, version);
        }

        // A question to somebody is answered by them, unless the two have had the table to themselves
        if (last.Asks is { } asked && asked != last.Who && !HaveHadTheTable(last.Who!.Value, asked))
        {
            return asked;
        }

        return Fairest(last.Who!.Value, version);
    }

    /// <summary>The adviser that the next turn of <paramref name="seat"/> has to answer by name, or null when it answers the person or opens the table.</summary>
    public Seat? Answering(Seat seat)
    {
        if (AnswersPerson(seat))
        {
            return null;
        }

        return LastTurn?.Who is { } last && last != seat ? last : null;
    }

    private bool HaveHadTheTable(Seat one, Seat other)
    {
        var turns = _record.Where(s => s.Who != null).TakeLast(3).ToList();
        return turns.Count == 3 && turns.All(s => s.Who == one || s.Who == other);
    }

    /// <summary>Not the last speaker. Then whoever has spoken least, then somebody on the other side, then whoever has waited longest.</summary>
    private Seat Fairest(Seat last, int version)
    {
        var lastSide = Math.Sign(_stances[(int)last]);
        return Enum.GetValues<Seat>()
            .Where(s => s != last)
            .OrderBy(TurnsOf)
            .ThenBy(s => Math.Sign(_stances[(int)s]) != lastSide ? 0 : 1)
            .ThenBy(s => _record.FindLastIndex(r => r.Who == s))
            .ThenBy(s => Tally.Mix(_seed, (int)s, version))
            .First();
    }

    /// <summary>Everybody who has spoken since this adviser last did: the keys of advisers, and <see cref="Table.You"/> for the person.</summary>
    public IReadOnlySet<string> HeardSince(Seat seat)
    {
        var from = _record.FindLastIndex(s => s.Who == seat) + 1;
        return _record.Skip(from).Where(s => s.Who != seat).Select(s => s.Who is { } who ? Table.Of(who).Key : Table.You).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Where an adviser would stand after a turn in which they claim a stance. While the table opens, only the person's own words move anybody:
    /// the advisers have not heard each other out yet.
    /// </summary>
    public (int Stance, string? By) Stand(Seat seat, int claimed, string? movedBy)
    {
        var (after, by) = Tally.Step(_stances[(int)seat], claimed, movedBy, seat, HeardSince(seat));
        return Phase == Phase.Opening && by != Table.You ? (_stances[(int)seat], null) : (after, by);
    }

    /// <summary>Puts a turn on the record. Only the adviser whose turn it is may speak.</summary>
    /// <param name="claimed">Where the adviser says they stand now. It counts only as far as <see cref="Tally.Step"/> lets it.</param>
    /// <param name="movedBy">Whose point moved them, as the adviser says it.</param>
    public Said Take(Seat seat, string words, int claimed, string? movedBy = null, Seat? asks = null, bool isStock = false)
    {
        if (seat != Next())
        {
            throw new InvalidOperationException($"It is not the turn of {seat}");
        }

        var before = _stances[(int)seat];
        var (after, by) = isStock ? (before, null) : Stand(seat, claimed, movedBy);
        var said = new Said(_record.Count + 1, seat, words, Answering(seat), asks == seat ? null : asks, after, isStock);
        _record.Add(said);

        if (after != before)
        {
            _stances[(int)seat] = after;
            _moves.Add(new Move(said.Number, seat, before, after, by!));
        }

        if (Phase == Phase.Arguing)
        {
            ArguingSoFar++;
        }
        else if (Enum.GetValues<Seat>().All(s => TurnsOf(s) > 0))
        {
            Phase = Phase.Arguing;
        }

        return said;
    }

    /// <returns>Why the person can't cut in now, or null.</returns>
    public string? WhyNotHear() => Phase == Phase.Closed ? "The table has finished with this one." : Words >= MostWords ? "The table has heard you eight times. Let the advisers finish." : null;

    /// <summary>The person cuts in with a fact or a challenge.</summary>
    public Said Hear(string words)
    {
        if (WhyNotHear() is { } reason)
        {
            throw new InvalidOperationException(reason);
        }

        var said = new Said(_record.Count + 1, null, words, null, null, 0, false);
        _record.Add(said);
        return said;
    }

    /// <summary>The turn that was being said was cut short.</summary>
    public void Cut(int number)
    {
        var at = _record.FindIndex(s => s.Number == number && s.Who != null);

        if (at >= 0)
        {
            _record[at] = _record[at] with { IsCut = true };
        }
    }

    /// <summary>Whether the table stops here and writes its memo.</summary>
    /// <param name="elapsed">How long the debate has run.</param>
    public bool ShouldEnd(TimeSpan elapsed)
    {
        // Everybody has to open, and nobody is left unanswered
        if (Phase != Phase.Arguing || IsPersonWaiting || Owed != null)
        {
            return false;
        }

        if (ArguingSoFar >= Budget || elapsed >= Longest)
        {
            return true;
        }

        if (ArguingSoFar < LeastArguingTurns)
        {
            return false;
        }

        var recent = _record.TakeLast(SettledAfter).ToList();
        var from = recent[0].Number;
        return recent.All(s => s.Who != null) && !_moves.Any(m => m.Turn >= from);
    }

    /// <returns>Why the person can't have the table wrap up now, or null.</returns>
    public string? WhyNotWrapUp() => Phase switch
    {
        Phase.Opening => "Everybody gets to open first.",
        Phase.Closed => "The table is already writing its memo.",
        _ => null,
    };

    public void Close() => Phase = Phase.Closed;
}

/// <summary>The arithmetic of positions: what counts as a split, and when a change of mind counts.</summary>
public static class Tally
{
    // Who takes a side when the table would otherwise agree before anybody has spoken: the temperaments that lean that way come first
    private static readonly Seat[] FirstFor = [Seat.Builder, Seat.Advocate, Seat.LongView, Seat.Accountant, Seat.Sceptic];
    private static readonly Seat[] FirstAgainst = [Seat.Sceptic, Seat.Accountant, Seat.LongView, Seat.Advocate, Seat.Builder];

    /// <summary>The stances a table opens with: each within the scale, and at least one adviser for and one against.</summary>
    public static int[] Split(IReadOnlyList<int> wanted)
    {
        var stances = Enumerable.Range(0, Table.Seats).Select(i => i < wanted.Count ? Stance.Clamp(wanted[i]) : Table.All[i].Lean > 0 ? 1 : -1).ToArray();

        if (!stances.Any(s => s > 0))
        {
            var seat = FirstFor.OrderByDescending(s => stances[(int)s]).First();
            stances[(int)seat] = 1;
        }

        if (!stances.Any(s => s < 0))
        {
            var seat = FirstAgainst.OrderBy(s => stances[(int)s]).First();
            stances[(int)seat] = -1;
        }

        return stances;
    }

    /// <summary>The table opens with the strongest voice of one side, then the strongest of the other, and goes on by turns between the sides. The seed decides which side begins. The undecided speak last.</summary>
    public static IReadOnlyList<Seat> OpeningOrder(IReadOnlyList<int> stances, int seed)
    {
        var seats = Enum.GetValues<Seat>();
        var sideFor = new Queue<Seat>(seats.Where(s => stances[(int)s] > 0).OrderByDescending(s => stances[(int)s]).ThenBy(s => Mix(seed, (int)s, 0)));
        var sideAgainst = new Queue<Seat>(seats.Where(s => stances[(int)s] < 0).OrderBy(s => stances[(int)s]).ThenBy(s => Mix(seed, (int)s, 0)));
        var order = new List<Seat>();
        var isForNext = Mix(seed, 7, 0) % 2 == 0;

        while (sideFor.Count + sideAgainst.Count > 0)
        {
            var from = isForNext && sideFor.Count > 0 || sideAgainst.Count == 0 ? sideFor : sideAgainst;
            order.Add(from.Dequeue());
            isForNext = !isForNext;
        }

        order.AddRange(seats.Where(s => stances[(int)s] == 0).OrderBy(s => Mix(seed, (int)s, 0)));
        return order;
    }

    /// <summary>
    /// A change of mind counts only one step at a time, and only when the adviser names somebody else who has spoken since their own last turn.
    /// </summary>
    /// <param name="heard">Who has spoken since: keys of advisers, and <see cref="Table.You"/>.</param>
    /// <returns>Where the adviser stands now, and by whom they were moved when they were.</returns>
    public static (int Stance, string? By) Step(int before, int claimed, string? movedBy, Seat self, IReadOnlySet<string> heard)
    {
        var step = Math.Sign(Stance.Clamp(claimed) - before);

        if (step == 0)
        {
            return (before, null);
        }

        var named = movedBy?.Trim() ?? "";
        var by = string.Equals(named, Table.You, StringComparison.OrdinalIgnoreCase) || named.StartsWith("the person", StringComparison.OrdinalIgnoreCase) ? Table.You : Table.OfKey(named)?.Key;

        if (by == null || by == Table.Of(self).Key || !heard.Contains(by))
        {
            return (before, null);
        }

        return (before + step, by);
    }

    /// <summary>How many are for, against and undecided.</summary>
    public static (int For, int Against, int Undecided) Count(IReadOnlyList<int> stances) => (stances.Count(s => s > 0), stances.Count(s => s < 0), stances.Count(s => s == 0));

    /// <summary>The count in words, as the memo's first line.</summary>
    public static string Headline(IReadOnlyList<int> stances)
    {
        var (pro, con, open) = Count(stances);
        var undecided = open == 0 ? "" : $", {open} undecided";

        if (pro == Table.Seats || con == Table.Seats)
        {
            return $"All five are {(pro > 0 ? "for" : "against")}";
        }

        if (open == Table.Seats)
        {
            return "All five are undecided";
        }

        if (pro == con)
        {
            return $"The table is split, {pro} to {con}{undecided}";
        }

        return $"The table leans {(pro > con ? "for" : "against")}, {Math.Max(pro, con)} to {Math.Min(pro, con)}{undecided}";
    }

    /// <summary>A number that depends only on what it is given, to break a tie the same way every time.</summary>
    public static int Mix(int seed, int a, int b)
    {
        unchecked
        {
            var x = (uint)seed * 2654435761u ^ (uint)(a + 1) * 2246822519u ^ (uint)(b + 1) * 3266489917u;
            x ^= x >> 15;
            x *= 2246822519u;
            x ^= x >> 13;
            return (int)(x & 0x7FFFFFFF);
        }
    }
}
