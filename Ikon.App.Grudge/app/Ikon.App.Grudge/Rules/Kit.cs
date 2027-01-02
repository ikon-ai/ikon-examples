/// <summary>The boss's kit of parts: every attack that a form may use.</summary>
public enum AttackKind
{
    [Description("Slaps the floor where somebody stands. With a side it slaps a second time, where a dodge to that side ends")]
    Slap,

    [Description("Sweeps an arm across the floor close to him, and back again")]
    Sweep,

    [Description("Stomps, and a ring runs outwards over the floor")]
    Stomp,

    [Description("Throws his giant comb in a line, and it comes back the same way. A pillar stops it")]
    Comb,

    [Description("Puffs a cloud of perfume that stays for a while, behind a pillar too")]
    Perfume,

    [Description("Holds up a hand mirror that sends back everything thrown from far away")]
    Mirror,

    [Description("Turns around with a jet of hairspray that reaches everywhere except behind a pillar")]
    Spray,

    [Description("Jumps belly first on somebody, however far away")]
    Flop,

    [Description("Shakes curlers out of his hair, and they rain down")]
    Curlers,

    /// <summary>What the mirror sends back. A plan can't ask for it.</summary>
    Return,
}

/// <summary>Sides as seen by the person who is attacked and faces the boss.</summary>
public enum Side
{
    None,
    Left,
    Right,
    Back,

    [Description("Only for Slap: a second slap in the same place a moment later, for the friend who comes to help")]
    Stay,
}

/// <summary>Whom an attack goes for.</summary>
public enum Aim
{
    Anyone,
    Nearest,
    Farthest,

    [Description("Whoever has hurt him most")]
    Leader,

    [Description("Whoever hides behind a pillar")]
    Hider,

    [Description("The friend who gets the most help")]
    Favourite,

    [Description("Whoever dodges most often to the side of this attack")]
    Dodger,
}

/// <summary>An attack that goes on. Everything that it will do follows from these numbers, so the browsers draw it from them.</summary>
public sealed class Attack
{
    public required int Id { get; init; }
    public required AttackKind Kind { get; init; }
    public Side Side { get; init; }
    public required int Start { get; init; }

    /// <summary>Steps of warning before it strikes.</summary>
    public required int Warn { get; init; }

    /// <summary>Where it strikes. It follows its target until it is locked.</summary>
    public double X { get; set; }
    public double Z { get; set; }

    /// <summary>The second place of a slap, or the pillar that stops a comb.</summary>
    public double X2 { get; set; }
    public double Z2 { get; set; }

    /// <summary>The boss's place when it was locked, and the way from there to the target.</summary>
    public double FromX { get; set; }
    public double FromZ { get; set; }
    public double Angle { get; set; }

    public int Target { get; init; } = -1;
    public bool IsLocked { get; set; }

    /// <summary>Who has been hit already.</summary>
    public HashSet<int> Hit { get; } = [];

    /// <summary>Who has slipped past it already.</summary>
    public HashSet<int> Missed { get; } = [];

    public int StrikesAt => Start + Warn;
}

/// <summary>When and where each attack strikes. The numbers to tune are here. attacks.ts draws the same shapes.</summary>
public static class Kit
{
    /// <summary>Steps before the strike when an attack stops following its target.</summary>
    public const int Lock = 27;

    public const double SlapRadius = 3.2;
    public const double SideStep = 5.6;
    public const double SecondRadius = 2.8;

    /// <summary>Long enough after the first that somebody who dodged into it can still run out.</summary>
    public const int SecondSlap = 34;
    public const int StaySlap = 58;
    public const double SweepReach = 9.6;
    public const int SweepSteps = 34;

    /// <summary>Steps after which the arm comes back the same way.</summary>
    public const int SweepBack = 50;
    public const double SweepTurn = 2.7;
    public const double RingSpeed = 15;
    public const double CombSpeed = 27;
    public const double CombLength = 25;
    public const double CloudRadius = 4.2;
    public const int CloudSteps = 260;
    public const int MirrorSteps = 180;

    /// <summary>What is thrown from farther away than this comes back from the mirror.</summary>
    public const double FarAway = 12;

    public const int SpraySteps = 160;
    public const double SprayTurn = 3.3;
    public const double FlopRadius = 5.8;
    public const double CurlerRadius = 1.9;
    public const int CurlerEvery = 9;
    public const int Curlers = 9;
    public const double ReturnRadius = 1.9;

    public static bool TakesSide(AttackKind kind) => kind is AttackKind.Slap or AttackKind.Sweep or AttackKind.Spray;

    /// <summary>Steps of warning at the ordinary pace.</summary>
    public static int WarnSteps(AttackKind kind) => kind switch
    {
        AttackKind.Slap => 64,
        AttackKind.Sweep => 60,
        AttackKind.Stomp => 56,
        AttackKind.Comb => 60,
        AttackKind.Perfume => 60,
        AttackKind.Mirror => 34,
        AttackKind.Spray => 66,
        AttackKind.Flop => 78,
        AttackKind.Curlers => 66,
        _ => 40,
    };

    /// <summary>Steps after the first strike until nothing is left of it.</summary>
    public static int LastSteps(AttackKind kind, Side side) => kind switch
    {
        AttackKind.Slap => side == Side.Stay ? StaySlap + 6 : SecondSlap + 6,
        AttackKind.Sweep => SweepBack + SweepSteps,
        AttackKind.Stomp => (int)((Mover.Arena * 2 - Mover.BossRadius) / RingSpeed * Mover.Rate),
        AttackKind.Comb => CombTurn * 2,
        AttackKind.Perfume => CloudSteps,
        AttackKind.Mirror => MirrorSteps,
        AttackKind.Spray => SpraySteps,
        AttackKind.Flop => 40,
        AttackKind.Curlers => Curlers * CurlerEvery + 6,
        _ => 6,
    };

    /// <summary>Steps after the first strike until the boss may begin the next attack. A cloud and a mirror go on beside it.</summary>
    public static int BusySteps(AttackKind kind, Side side) => kind switch
    {
        AttackKind.Perfume or AttackKind.Mirror => 24,
        AttackKind.Stomp => 40,
        _ => LastSteps(kind, side),
    };

    /// <summary>Steps until the comb turns back.</summary>
    public static int CombTurn => (int)(CombLength / CombSpeed * Mover.Rate);

    public static bool IsOver(Attack a, int step) => step > a.StrikesAt + LastSteps(a.Kind, a.Side);

    /// <summary>Whether an attack strikes a body in a step.</summary>
    public static bool Strikes(Attack a, int step, double x, double y, double z, int pillars)
    {
        var t = step - a.StrikesAt;

        if (t < 0)
        {
            return false;
        }

        var (dx, dz) = (x - a.FromX, z - a.FromZ);
        var far = Mover.Far(dx, dz);

        switch (a.Kind)
        {
            case AttackKind.Slap:
                return y < 3 && ((t <= 2 && Mover.Far(x - a.X, z - a.Z) < SlapRadius) || (IsSecond(a.Side, t) && Mover.Far(x - a.X2, z - a.Z2) < SecondRadius));

            case AttackKind.Sweep:
                return t is <= SweepSteps or >= SweepBack and <= SweepBack + SweepSteps && y < 3 && far < SweepReach && Math.Abs(Turn(SweepAngle(a, t), Math.Atan2(dx, dz))) < 0.16;

            case AttackKind.Stomp:
                return y < 1 && Math.Abs(far - RingRadius(t)) < 0.8;

            case AttackKind.Comb:
                var reach = CombReach(a, t);
                var (cx, cz) = (a.FromX + Math.Sin(a.Angle) * reach, a.FromZ + Math.Cos(a.Angle) * reach);
                return t <= CombTurn * 2 && y < 2.5 && Mover.Far(x - cx, z - cz) < 1.9;

            case AttackKind.Perfume:
                return t <= CloudSteps && y < 4 && Mover.Far(x - a.X, z - a.Z) < CloudRadius;

            case AttackKind.Spray:
                return t <= SpraySteps && y < 3.5 && Math.Abs(Turn(SprayAngle(a, t), Math.Atan2(dx, dz))) < 0.075 && !IsBehindPillar(a.FromX, a.FromZ, x, z, pillars);

            case AttackKind.Flop:
                return y < 3 && t <= 2 && Mover.Far(x - a.X, z - a.Z) < FlopRadius;

            case AttackKind.Curlers:
                var i = t / CurlerEvery;

                if (i >= Curlers || t % CurlerEvery > 2 || y > 3)
                {
                    return false;
                }

                var spot = Spot(a.Id, i);
                return Mover.Far(x - a.X - spot.X, z - a.Z - spot.Z) < CurlerRadius;

            case AttackKind.Return:
                return y < 3 && t <= 2 && Mover.Far(x - a.X, z - a.Z) < ReturnRadius;

            default:
                return false;
        }
    }

    public static double RingRadius(int t) => Mover.BossRadius + RingSpeed * t / Mover.Rate;

    public static double SweepAngle(Attack a, int t) => a.Angle + Way(a.Side) * SweepTurn * (0.5 - (double)(t <= SweepSteps ? t : Math.Clamp(SweepBack + SweepSteps - t, 0, SweepSteps)) / SweepSteps);

    public static double SprayAngle(Attack a, int t) => a.Angle + Way(a.Side) * SprayTurn * (0.5 - (double)t / SpraySteps);

    /// <summary>How far away from the boss the comb is.</summary>
    public static double CombReach(Attack a, int t)
    {
        var out_ = CombSpeed * Math.Min(t, CombTurn * 2 - t) / Mover.Rate;
        // X2 is where a pillar stops it, and there it waits until it comes back
        return Math.Max(0, a.X2 > 0 ? Math.Min(out_, a.X2) : out_);
    }

    /// <summary>Where a curler lands, from the middle of the rain.</summary>
    public static (double X, double Z) Spot(int id, int i)
    {
        // The first falls right on the target and the others around it, evenly but never twice the same
        var turn = id * 1.7 + i * 2.399963;
        var far = i == 0 ? 0 : 1.6 + 2.4 * Math.Sqrt(i);
        return (Math.Sin(turn) * far, Math.Cos(turn) * far);
    }

    /// <summary>Whether a pillar stands between the boss and a place.</summary>
    public static bool IsBehindPillar(double bossX, double bossZ, double x, double z, int pillars) => PillarBetween(bossX, bossZ, x, z, 0.35, pillars) >= 0;

    /// <returns>The pillar that is hit on the way from one place to another, or -1.</returns>
    public static int PillarBetween(double fromX, double fromZ, double toX, double toZ, double wide, int pillars)
    {
        var (dx, dz) = (toX - fromX, toZ - fromZ);
        var length = dx * dx + dz * dz;

        for (var i = 0; i < Mover.Pillars.Count; i++)
        {
            var p = Mover.Pillars[i];

            if ((pillars & (1 << i)) == 0 || length < 1)
            {
                continue;
            }

            var along = ((p.X - fromX) * dx + (p.Z - fromZ) * dz) / length;

            if (along is > 0 and < 1 && Mover.Far(fromX + dx * along - p.X, fromZ + dz * along - p.Z) < p.R + wide)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The way from one angle to another, the short way around.</summary>
    public static double Turn(double from, double to)
    {
        var turn = (to - from) % (Math.PI * 2);
        return turn > Math.PI ? turn - Math.PI * 2 : turn < -Math.PI ? turn + Math.PI * 2 : turn;
    }

    private static bool IsSecond(Side side, int t) => side switch
    {
        Side.None => false,
        Side.Stay => t is >= StaySlap and <= StaySlap + 2,
        _ => t is >= SecondSlap and <= SecondSlap + 2,
    };

    // An attack comes from its side. Seen by somebody who faces the boss, angles grow to the right
    private static double Way(Side side) => side == Side.Left ? -1 : 1;
}
