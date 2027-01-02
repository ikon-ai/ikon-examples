/// <summary>How good a computer hand is.</summary>
/// <param name="Reaction">Seconds between two looks at the panel.</param>
/// <param name="Slip">How often a look is wasted, or a contact gets the wrong name, 0 to 1.</param>
/// <param name="Listens">Seconds of listening before sonar names something.</param>
/// <param name="IsCareless">Runs fast and loud, wanders off the ordered depth, and lets the reactor run hot.</param>
public sealed record Skill(double Reaction, double Slip, double Listens, bool IsCareless = false)
{
    /// <summary>The crew that proves a mission.</summary>
    public static Skill Steady { get; } = new(0.5, 0, 3);

    /// <summary>The hands that stand in for people at the stations nobody has taken. A person who pays attention is quicker.</summary>
    public static Skill StandIn { get; } = new(2, 0.05, 5);

    /// <summary>People in their first dive, who look up rarely and forget things.</summary>
    public static Skill Beginner { get; } = new(4, 0.3, 8, IsCareless: true);
}

/// <summary>
/// A computer hand at one station. It moves the same controls as a person, and does not act on what sonar has not named:
/// the helm steers by the chart, and the chart has only what sonar has named.
/// </summary>
public sealed class Hand(Station station, Skill skill, Random random)
{
    private double _nextAt;
    private double _listened;
    private double _wander;
    private Contact? _target;

    public Station Station { get; } = station;

    public void Act(Dive dive)
    {
        // Sonar turns its dial and a crank is worked all the time. The rest is decided at each look
        if (Station == Station.Sonar)
        {
            Sweep(dive);
        }

        if (Station == Station.Repairs && dive.WaterIn((Space)dive[Control.PumpAt]) > 0.1 && dive.PumpPower < 10)
        {
            dive.Set(Control.Crank, 1);
        }

        if (dive.Time < _nextAt)
        {
            return;
        }

        _nextAt = dive.Time + skill.Reaction * (0.7 + 0.6 * random.NextDouble());

        if (random.NextDouble() < skill.Slip)
        {
            return;
        }

        switch (Station)
        {
            case Station.Helm:
                Steer(dive);
                break;

            case Station.Engine:
                Share(dive);
                break;

            case Station.Repairs:
                Mend(dive);
                break;
        }
    }

    private static Contact? NamedPatrol(Dive dive) => dive.Contacts.Where(c => c is { Thing.Kind: Kind.Patrol, IsNamed: true }).MinBy(c => c.Range);

    private static bool IsPatrolNear(Dive dive) => dive.IsHunted || NamedPatrol(dive) is { Range: < 700 };

    private void Steer(Dive dive)
    {
        var leg = dive.Leg;
        var course = dive.IsWaypointKnown ? Angles.Bearing(dive.X, dive.Y, leg.X, leg.Y) : dive.Heading;
        var far = Math.Sqrt((leg.X - dive.X) * (leg.X - dive.X) + (leg.Y - dive.Y) * (leg.Y - dive.Y));
        var isUp = leg.Kind is LegKind.Surface or LegKind.Snorkel;
        var want = isUp ? 0 : (leg.DepthMin + leg.DepthMax) / 2;

        if (skill.IsCareless)
        {
            _wander = Math.Clamp(_wander + (random.NextDouble() - 0.5) * 30, -45, 45);
            want = isUp ? 0 : Math.Max(10, want + _wander);
        }

        var patrol = NamedPatrol(dive);

        if (!isUp && dive.Mission.Layer > 0 && (dive.IsHunted || patrol is { Range: < 1300 }))
        {
            want = Math.Max(want, dive.Mission.Layer + 25);
        }

        foreach (var rocks in dive.Contacts.Where(c => c is { Thing.Kind: Kind.Rocks, IsNamed: true, Range: < 350 } && Math.Abs(Angles.Turn(dive.Heading, c.Bearing)) < 50))
        {
            want = Math.Min(want, rocks.Thing.Top - 15);
        }

        want = Math.Min(want, dive.SafeDepth - 25);

        // In a storm on the surface the bow goes into the waves
        if (leg.Kind == LegKind.Snorkel && dive.Mission.Storm is { } storm && !skill.IsCareless)
        {
            course = storm.From;
        }

        if (leg.Kind == LegKind.Hold && dive.IsWaypointKnown && far < Dive.Feel.ReachOfHold * 0.6)
        {
            course = dive.Heading;
        }

        dive.Set(Control.Rudder, Angles.Turn(dive.Heading, course) / 30);
        var deeper = want - dive.Depth;
        var sink = Math.Clamp(deeper * 0.05, -1.6, 1.6);
        dive.Set(Control.Planes, -deeper / 25);
        dive.Set(Control.Ballast, (sink - dive.Sink) * 0.9);

        var bell = skill.IsCareless ? 4 : 3;

        if (!skill.IsCareless && IsPatrolNear(dive))
        {
            bell = 2;
        }

        if (leg.Kind == LegKind.Hold && dive.IsWaypointKnown && far < Dive.Feel.ReachOfHold)
        {
            bell = far < Dive.Feel.ReachOfHold * 0.6 ? 0 : 1;
        }
        else if (leg.Kind == LegKind.Snorkel && dive.Depth < 3)
        {
            bell = 1;
        }

        dive.Set(Control.Telegraph, bell);
    }

    private void Share(Dive dive)
    {
        var wettest = dive.Water.Max();
        var isQuiet = IsPatrolNear(dive) && !skill.IsCareless;
        dive.Set(Control.Motors, 1);
        dive.Set(Control.Pumps, wettest < 0.02 ? 0 : isQuiet && wettest < 0.35 ? 0.3 : 1);
        dive.Set(Control.Hydrophones, dive.Battery < 15 ? 0.4 : 1);
        dive.Set(Control.Air, dive.Air < 19.5 ? 1 : 0.6);
        var cap = Math.Max(0.05, dive.Mission.ReactorCap * (1 - 0.7 * dive.WaterIn(Space.Reactor)));
        var rods = Math.Clamp(dive.Demand / (100 * cap) + (dive.Battery < 60 ? 0.12 : 0.03), 0.2, 1);
        var hot = skill.IsCareless ? 96 : 84;

        if (dive.Heat > hot)
        {
            rods = Math.Min(rods, 0.45);
        }

        dive.Set(Control.Rods, rods);
        dive.Set(Control.Vent, dive.Heat > (isQuiet ? 93 : 72) && !skill.IsCareless ? 1 : 0);
    }

    private void Sweep(Dive dive)
    {
        if (_target is not { IsNamed: false, Signal: > 0 })
        {
            _target = dive.Contacts.Where(c => c is { IsNamed: false, Signal: > 0 }).MaxBy(c => c.Signal);
            _listened = 0;
        }

        if (_target == null)
        {
            dive.Set(Control.Bearing, dive[Control.Bearing] + 30 * Dive.Dt);
            return;
        }

        var turn = Angles.Turn(dive[Control.Bearing], _target.Bearing);
        dive.Set(Control.Bearing, dive[Control.Bearing] + Math.Clamp(turn, -40 * Dive.Dt, 40 * Dive.Dt));

        if (Math.Abs(turn) > 6 || dive.SonarLock > 0)
        {
            return;
        }

        _listened += Dive.Dt;

        if (_listened >= skill.Listens)
        {
            _listened = 0;
            var kind = random.NextDouble() < skill.Slip ? (Kind)random.Next(4) : _target.Thing.Kind;
            dive.Set(Control.Name, (int)kind);
        }
    }

    private void Mend(Dive dive)
    {
        var wettest = Array.IndexOf(dive.Water, dive.Water.Max());
        dive.Set(Control.PumpAt, wettest);
        var burning = Array.IndexOf(dive.Fire, dive.Fire.Max());

        if (dive.Fire[burning] > 0)
        {
            dive.Set(Control.GoTo, burning);
            dive.Set(Control.Douse, 1);
            dive.Set(Control.Patch, 0);
            return;
        }

        dive.Set(Control.Douse, 0);

        if (dive.Leaks.MaxBy(l => l.Size * (1 - l.Patched * 0.5)) is { } leak)
        {
            dive.Set(Control.GoTo, (int)leak.Where);
            dive.Set(Control.Patch, 1);
        }
        else
        {
            dive.Set(Control.Patch, 0);
        }
    }
}

/// <summary>Plays a whole dive with computer hands at every station.</summary>
public static class Trial
{
    public sealed record Result(Ending Ending, double Seconds, double Deepest, double MostWater, int Charges, bool WasHunted, IReadOnlyList<(double At, Happening What)> Happened);

    /// <summary>No dive lasts longer than this: the longest mission's time (MissionRules.Check) and Dive.Feel.Overtime are less.</summary>
    public const double LongestSeconds = 900;

    /// <param name="longest">The dive is broken off after this many seconds.</param>
    /// <param name="nobodyAt">A station that is left without a hand.</param>
    public static Result Run(Mission mission, Skill skill, int seed, double longest = LongestSeconds, Station? nobodyAt = null)
    {
        var dive = new Dive(mission, seed);
        var random = new Random(seed * 7919 + 13);
        var hands = Enum.GetValues<Station>().Where(s => s != nobodyAt).Select(s => new Hand(s, skill, random)).ToArray();
        var happened = new List<(double, Happening)>();
        double deepest = 0, wettest = 0;
        var (charges, wasHunted) = (0, false);

        while (dive.Ending == Ending.None && dive.Time < longest)
        {
            foreach (var hand in hands)
            {
                hand.Act(dive);
            }

            foreach (var what in dive.Step())
            {
                happened.Add((dive.Time, what));
                charges += what.What == What.Charge ? 1 : 0;
                wasHunted |= what.What == What.Heard;
            }

            deepest = Math.Max(deepest, dive.Depth);

            foreach (var water in dive.Water)
            {
                wettest = Math.Max(wettest, water);
            }
        }

        return new Result(dive.Ending, dive.Time, deepest, wettest, charges, wasHunted, happened);
    }
}
