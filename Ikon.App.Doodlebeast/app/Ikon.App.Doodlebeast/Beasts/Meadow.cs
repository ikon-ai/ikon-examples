/// <summary>What a creature is doing. The browser draws each of these in its own way (frontend-node/src/lib/meadow/puppet.ts).</summary>
public enum Doing { Arrive, Wander, Rest, Play, Chase, Flee, Hide, Seek, Give, Take, Startled }

/// <summary>A creature as the meadow needs it.</summary>
public sealed record Dweller(string Id, Gait Gait, IReadOnlyList<Trait> Traits);

/// <summary>
/// One stretch of a creature's life: from a place to a place between two moments. The server sends these and every browser draws the way in between,
/// so all screens show the same meadow without a message for each frame.
/// </summary>
/// <param name="Start">Seconds on the meadow's clock.</param>
/// <param name="With">The other creature of a meeting.</param>
/// <param name="FromHeight">How high it flies at the start of the move, from 0 on the ground to 1.</param>
/// <param name="Height">How high it flies at the end.</param>
public sealed record Move(string Id, Doing Doing, double FromX, double FromY, double ToX, double ToY, double Start, double End, string? With = null, double FromHeight = 0, double Height = 0)
{
    public (double X, double Y) At(double now)
    {
        var done = End <= Start ? 1 : Math.Clamp((now - Start) / (End - Start), 0, 1);

        // At its end it is where it was going, to the last digit: sums of fractions come out a hair beside it
        return done >= 1 ? (ToX, ToY) : (FromX + (ToX - FromX) * done, FromY + (ToY - FromY) * done);
    }
}

/// <summary>Two creatures have met.</summary>
/// <param name="Lead">The one that chases, hides or gives.</param>
public sealed record Met(string Lead, string Other, MeetKind Kind, double At);

/// <summary>
/// The meadow: where every creature is and what it does next. Places are fractions: x from left to right, y from the back of the meadow (0) to the front (1).
/// It has no clock of its own. Whoever runs it says what time it is.
/// </summary>
public sealed class Meadow(int seed)
{
    public const int Most = 30;

    /// <summary>Where a new creature climbs off its sheet.</summary>
    public static readonly (double X, double Y) Sheet = (0.5, 0.8);

    /// <summary>The bushes a creature can hide behind.</summary>
    public static readonly IReadOnlyList<(double X, double Y)> Hides = [(0.13, 0.4), (0.84, 0.28), (0.27, 0.9)];

    public const double Left = 0.05, Right = 0.95, Back = 0.08, Front = 0.96;

    /// <summary>Two free creatures this near each other meet. A step in depth counts half, because the meadow is seen from the side.</summary>
    public const double MeetRange = 0.085;

    /// <summary>How long a creature is left alone after a meeting.</summary>
    public const double Alone = 9;
    public const double ArriveTime = 3.4;

    /// <summary>How often a free creature's next walk leads to another free creature, in a meadow of three. In a crowd they meet anyway, so it is less the more there are.</summary>
    public const double Sociable = 0.5;
    public const double MeetTime = 4.6;

    /// <summary>How far apart two creatures stand that do something together, so that both can be seen.</summary>
    public const double Apart = 0.11;

    private readonly Random _random = new(seed);
    private readonly Dictionary<string, Dweller> _dwellers = [];
    private readonly Dictionary<string, Move> _moves = [];
    private readonly Dictionary<string, double> _freeAt = [];
    private readonly Dictionary<string, string> _lastMet = [];

    /// <summary>Goes up with every change, so that a reader knows when to look again.</summary>
    public int Version { get; private set; }

    public int Count => _dwellers.Count;

    public IReadOnlyCollection<Move> Moves => _moves.Values;

    public bool Has(string id) => _dwellers.ContainsKey(id);

    /// <param name="isNew">A new creature climbs off its sheet in the middle. One that lived here before is already somewhere.</param>
    public bool Add(Dweller dweller, double now, bool isNew)
    {
        if (_dwellers.ContainsKey(dweller.Id) || _dwellers.Count >= Most)
        {
            return false;
        }

        _dwellers[dweller.Id] = dweller;

        if (isNew)
        {
            _moves[dweller.Id] = new Move(dweller.Id, Doing.Arrive, Sheet.X, Sheet.Y, Sheet.X, Sheet.Y, now, now + ArriveTime);
            _freeAt[dweller.Id] = now + ArriveTime + 2;
        }
        else
        {
            var (x, y) = Anywhere();
            _moves[dweller.Id] = new Move(dweller.Id, Doing.Rest, x, y, x, y, now, now + _random.NextDouble() * 2);
            _freeAt[dweller.Id] = now + 2 + _random.NextDouble() * 4;
        }

        Version++;
        return true;
    }

    public bool Remove(string id)
    {
        if (!_dwellers.Remove(id))
        {
            return false;
        }

        _moves.Remove(id);
        _freeAt.Remove(id);
        _lastMet.Remove(id);

        // Whoever was with it goes on alone
        foreach (var move in _moves.Values.Where(m => m.With == id).ToList())
        {
            _moves[move.Id] = move with { With = null };
        }

        Version++;
        return true;
    }

    /// <summary>A creature that somebody touched jumps, unless it is busy with another one.</summary>
    public bool Touch(string id, double now)
    {
        if (!_moves.TryGetValue(id, out var move) || move.Doing is not (Doing.Wander or Doing.Rest))
        {
            return false;
        }

        var (x, y) = move.At(now);
        _moves[id] = new Move(id, Doing.Startled, x, y, x, y, now, now + 1.3, null, HeightAt(move, now), HeightAt(move, now));
        Version++;
        return true;
    }

    /// <summary>Brings the meadow to a moment: creatures that finished what they did start something new, and those that came near each other meet.</summary>
    public IReadOnlyList<Met> Step(double now)
    {
        var met = new List<Met>();
        var free = _dwellers.Values.Where(d => IsFree(d.Id, now)).OrderBy(d => d.Id, StringComparer.Ordinal).ToList();
        var taken = new HashSet<string>();

        for (var i = 0; i < free.Count; i++)
        {
            for (var j = i + 1; j < free.Count && !taken.Contains(free[i].Id); j++)
            {
                var (a, b) = (free[i], free[j]);

                if (taken.Contains(b.Id) || (_lastMet.GetValueOrDefault(a.Id) == b.Id && _lastMet.GetValueOrDefault(b.Id) == a.Id && free.Count > 2))
                {
                    continue;
                }

                var ((ax, ay), (bx, by)) = (_moves[a.Id].At(now), _moves[b.Id].At(now));

                if (Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by) * 0.25) <= MeetRange)
                {
                    taken.Add(a.Id);
                    taken.Add(b.Id);
                    met.Add(Meet(a, b, now));
                }
            }
        }

        foreach (var dweller in _dwellers.Values.OrderBy(d => d.Id, StringComparer.Ordinal))
        {
            if (_moves[dweller.Id].End <= now)
            {
                _moves[dweller.Id] = Next(dweller, _moves[dweller.Id], now);
                Version++;
            }
        }

        return met;
    }

    private bool IsFree(string id, double now) => _moves[id].Doing is Doing.Wander or Doing.Rest && _freeAt.GetValueOrDefault(id) <= now;

    private static double HeightAt(Move move, double now)
    {
        var done = move.End <= move.Start ? 1 : Math.Clamp((now - move.Start) / (move.End - move.Start), 0, 1);
        return move.FromHeight + (move.Height - move.FromHeight) * done;
    }

    private Met Meet(Dweller first, Dweller second, double now)
    {
        var meeting = Meeting.Of([.. first.Traits], [.. second.Traits]);
        var (lead, other) = meeting.FirstLeads ? (first, second) : (second, first);
        var (leadAt, otherAt) = (_moves[lead.Id].At(now), _moves[other.Id].At(now));
        var (leadHeight, otherHeight) = (HeightAt(_moves[lead.Id], now), HeightAt(_moves[other.Id], now));
        var end = now + MeetTime;

        switch (meeting.Kind)
        {
            case MeetKind.Chase:
            {
                // The one that flees runs to the far side, and the chaser stays a step behind
                var toX = otherAt.X < 0.5 ? Right - _random.NextDouble() * 0.12 : Left + _random.NextDouble() * 0.12;
                var toY = Math.Clamp(otherAt.Y + (_random.NextDouble() - 0.5) * 0.3, Back, Front);
                var behind = toX > otherAt.X ? -Apart : Apart;
                Set(other, Doing.Flee, otherAt, (toX, toY), otherHeight, 0);
                Set(lead, Doing.Chase, leadAt, (Math.Clamp(toX + behind, Left, Right), toY), leadHeight, 0);
                break;
            }

            case MeetKind.Hide:
            {
                var bush = Hides.MinBy(h => (h.X - leadAt.X) * (h.X - leadAt.X) + (h.Y - leadAt.Y) * (h.Y - leadAt.Y));
                Set(lead, Doing.Hide, leadAt, bush, leadHeight, 0);
                Set(other, Doing.Seek, otherAt, (Math.Clamp(leadAt.X, Left, Right), Math.Clamp(leadAt.Y, Back, Front)), otherHeight, 0);
                break;
            }

            case MeetKind.Share:
            {
                // The giver walks up to the other one, who waits
                var side = leadAt.X <= otherAt.X ? -Apart : Apart;
                Set(other, Doing.Take, otherAt, otherAt, otherHeight, 0);
                Set(lead, Doing.Give, leadAt, (Math.Clamp(otherAt.X + side, Left, Right), otherAt.Y), leadHeight, 0);
                break;
            }

            default:
            {
                var middle = ((leadAt.X + otherAt.X) / 2, (leadAt.Y + otherAt.Y) / 2);
                var side = leadAt.X <= otherAt.X ? -Apart / 2 : Apart / 2;
                Set(lead, Doing.Play, leadAt, (Math.Clamp(middle.Item1 + side, Left, Right), middle.Item2), leadHeight, 0);
                Set(other, Doing.Play, otherAt, (Math.Clamp(middle.Item1 - side, Left, Right), middle.Item2), otherHeight, 0);
                break;
            }
        }

        (_lastMet[lead.Id], _lastMet[other.Id]) = (other.Id, lead.Id);
        Version++;
        return new Met(lead.Id, other.Id, meeting.Kind, now);

        void Set(Dweller who, Doing doing, (double X, double Y) from, (double X, double Y) to, double fromHeight, double height)
        {
            var with = who == lead ? other.Id : lead.Id;
            _moves[who.Id] = new Move(who.Id, doing, from.X, from.Y, to.X, to.Y, now, end, with, fromHeight, height);
            _freeAt[who.Id] = end + Alone;
        }
    }

    /// <summary>What a creature does when it has finished something: a walk, or a rest.</summary>
    private Move Next(Dweller dweller, Move last, double now)
    {
        var (x, y) = (last.ToX, last.ToY);
        var rests = dweller.Traits.Contains(Trait.Sleepy) ? 0.55 : dweller.Traits.Contains(Trait.Playful) ? 0.15 : 0.3;

        if (last.Doing is not (Doing.Rest or Doing.Arrive or Doing.Startled) && _random.NextDouble() < rests)
        {
            return new Move(dweller.Id, Doing.Rest, x, y, x, y, now, now + 1.2 + _random.NextDouble() * 2.4, null, last.Height, dweller.Gait == Gait.Fly ? last.Height * 0.4 : 0);
        }

        // A walk is short, so that a meadow looks busy and not like a race. Of two ways to go it takes the one with more room, or everybody would end up in one heap
        var (toX, toY) = Enumerable.Range(0, 2).Select(_ => Walk()).ToList().MaxBy(to => _moves.Values.Where(m => m.Id != dweller.Id).Select(m => m.At(now)).Select(at => (at.X - to.X) * (at.X - to.X) + (at.Y - to.Y) * (at.Y - to.Y)).DefaultIfEmpty(1).Min());

        (double X, double Y) Walk()
        {
            var angle = _random.NextDouble() * Math.PI * 2;
            var far = 0.1 + _random.NextDouble() * 0.28;
            return (Math.Clamp(x + Math.Cos(angle) * far, Left, Right), Math.Clamp(y + Math.Sin(angle) * far * 0.8, Back, Front));
        }

        // A creature that has been alone long enough often walks up to another one, or a meadow of three would rarely see a meeting
        var others = _dwellers.Keys.Where(id => id != dweller.Id && IsFree(id, now) && (_lastMet.GetValueOrDefault(dweller.Id) != id || _dwellers.Count == 2)).Order(StringComparer.Ordinal).ToList();

        if (others.Count > 0 && _freeAt.GetValueOrDefault(dweller.Id) <= now && _random.NextDouble() < Math.Min(Sociable, Sociable * 3 / _dwellers.Count))
        {
            var (otherX, otherY) = _moves[others[_random.Next(others.Count)]].At(now);
            (toX, toY) = (Math.Clamp(otherX + (x < otherX ? -0.03 : 0.03), Left, Right), otherY);
        }
        var length = Math.Sqrt((toX - x) * (toX - x) + (toY - y) * (toY - y));
        var height = dweller.Gait == Gait.Fly && _random.NextDouble() > 0.25 ? 0.3 + _random.NextDouble() * 0.7 : 0;
        return new Move(dweller.Id, Doing.Wander, x, y, toX, toY, now, now + Math.Max(0.8, length / Speed(dweller)), null, last.Height, height);
    }

    /// <summary>Widths of the meadow in a second.</summary>
    public static double Speed(Dweller dweller) =>
        (dweller.Gait switch { Gait.Fly => 0.1, Gait.Walk => 0.065, _ => 0.055 }) * (dweller.Traits.Contains(Trait.Sleepy) ? 0.75 : dweller.Traits.Contains(Trait.Playful) ? 1.2 : 1);

    private (double X, double Y) Anywhere() => (Left + _random.NextDouble() * (Right - Left), Back + _random.NextDouble() * (Front - Back));
}
