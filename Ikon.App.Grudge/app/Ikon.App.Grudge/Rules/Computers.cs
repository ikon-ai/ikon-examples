/// <summary>How a computer fighter fights. The tests give it a habit on purpose, and the trial uses ordinary ones.</summary>
/// <param name="Care">How often it sees an attack coming, 0 to 1.</param>
/// <param name="Side">The side it always dodges to, or None to look where there is room.</param>
/// <param name="Distance">How far from the boss it likes to be.</param>
/// <param name="Hides">It stands behind a pillar, and comes out to throw.</param>
/// <param name="Friend">The seat of the one friend that it helps, or -1 for anybody who is close.</param>
public sealed record Style(double Care, Side Side = Side.None, double Distance = 10, bool Hides = false, int Friend = -1)
{
    /// <summary>Somebody who has played a few rounds.</summary>
    public static Style Ordinary { get; } = new(0.8);
}

/// <summary>A computer fighter. It sees what a person sees: the warnings on the floor, but not the plan.</summary>
public sealed class Computer(Style style, int seed)
{
    // A dodge that starts this many steps before the strike slips past it
    private const int Early = 9;

    private readonly Random _luck = new(seed);
    private readonly Dictionary<int, int> _seen = [];
    private int _way = 1;

    public Hands Play(Fight fight, Fighter me)
    {
        var b = me.Body;
        var (dx, dz) = (fight.X - b.X, fight.Z - b.Z);
        var far = Math.Max(0.1, Mover.Far(dx, dz));
        var ahead = (X: dx / far, Z: dz / far);
        var right = (X: -ahead.Z, Z: ahead.X);
        var buttons = Buttons.Throw;

        if (me.Charge >= 1)
        {
            buttons |= Buttons.Special;
        }

        if (b.Cool == 0 && b.Stance == Stance.Free && IsStruckSoon(fight, b))
        {
            var (x, z) = WayOut(fight, b, ahead, right);
            return new Hands(x, z, buttons | Buttons.Dodge);
        }

        if (Danger(fight, b) is { } away)
        {
            return new Hands(away.X, away.Z, buttons);
        }

        if (Fallen(fight, me) is { } friend)
        {
            var reach = Math.Max(0.1, Mover.Far(friend.Body.X - b.X, friend.Body.Z - b.Z));
            return new Hands((friend.Body.X - b.X) / reach, (friend.Body.Z - b.Z) / reach, buttons);
        }

        if (style.Hides)
        {
            return Hide(fight, b, buttons);
        }

        if (_luck.Next(150) == 0)
        {
            _way = -_way;
        }

        // Walks around him, and keeps its distance
        var closer = Math.Clamp((far - style.Distance) / 2, -1, 1);
        return new Hands(ahead.X * closer + right.X * 0.5 * _way, ahead.Z * closer + right.Z * 0.5 * _way, buttons);
    }

    private bool IsStruckSoon(Fight fight, Body b)
    {
        foreach (var a in fight.Attacks)
        {
            if (!_seen.TryGetValue(a.Id, out var early))
            {
                _seen[a.Id] = early = _luck.NextDouble() < style.Care ? Early + _luck.Next(-4, 6) : -1;
            }

            if (early >= 0 && Kit.Strikes(a, fight.Step + early, b.X, b.Y, b.Z, fight.Pillars))
            {
                return true;
            }
        }

        return false;
    }

    private (double X, double Z) WayOut(Fight fight, Body b, (double X, double Z) ahead, (double X, double Z) right)
    {
        (Side Side, double X, double Z)[] ways = [(Side.Left, -right.X, -right.Z), (Side.Right, right.X, right.Z), (Side.Back, -ahead.X, -ahead.Z)];

        if (style.Side != Side.None)
        {
            var habit = ways.First(w => w.Side == style.Side);
            return (habit.X, habit.Z);
        }

        // A dodge should end where no second slap and no cloud will hit
        _luck.Shuffle(ways);
        var best = ways.FirstOrDefault(w => !fight.Attacks.Any(a => Enumerable.Range(6, 4).Any(i => Kit.Strikes(a, fight.Step + i * 4, b.X + w.X * 5.3, 0, b.Z + w.Z * 5.3, fight.Pillars))), ways[0]);
        return (best.X, best.Z);
    }

    /// <summary>The way out of a cloud, or out of the circle of a second slap.</summary>
    private (double X, double Z)? Danger(Fight fight, Body b)
    {
        foreach (var a in fight.Attacks.Where(a => _seen.GetValueOrDefault(a.Id, -1) >= 0))
        {
            var isSecond = a.Kind == AttackKind.Slap && a.Side != Side.None && fight.Step > a.StrikesAt;

            if (a.Kind != AttackKind.Perfume && !isSecond)
            {
                continue;
            }

            var (x, z) = isSecond ? (b.X - a.X2, b.Z - a.Z2) : (b.X - a.X, b.Z - a.Z);
            var far = Mover.Far(x, z);

            if (far < (isSecond ? Kit.SecondRadius : Kit.CloudRadius) + 1)
            {
                return far < 0.1 ? (1, 0) : (x / far, z / far);
            }
        }

        return null;
    }

    private Fighter? Fallen(Fight fight, Fighter me) =>
        fight.Fighters.FirstOrDefault(f => f != me && f.IsDown && (style.Friend < 0 ? Mover.Far(f.Body.X - me.Body.X, f.Body.Z - me.Body.Z) < 8 : f.Seat == style.Friend));

    private static Hands Hide(Fight fight, Body b, Buttons buttons)
    {
        var standing = Enumerable.Range(0, 3).Where(i => (fight.Pillars & (1 << i)) != 0).Select(i => Mover.Pillars[i]).ToList();

        if (standing.Count == 0)
        {
            return new Hands(0, 0, buttons);
        }

        var pillar = standing.MinBy(p => Mover.Far(p.X - b.X, p.Z - b.Z));
        var (ox, oz) = (pillar.X - fight.X, pillar.Z - fight.Z);
        var far = Math.Max(0.1, Mover.Far(ox, oz));
        // Out for a moment to throw when nothing is coming
        var aside = fight.Attacks.Any(a => fight.Step > a.StrikesAt - 50) ? 0 : 3.4;
        var (x, z) = (pillar.X + ox / far * 2.6 - oz / far * aside, pillar.Z + oz / far * 2.6 + ox / far * aside);
        var way = Mover.Far(x - b.X, z - b.Z);
        return way < 0.3 ? new Hands(0, 0, buttons) : new Hands((x - b.X) / way, (z - b.Z) / way, buttons);
    }
}
