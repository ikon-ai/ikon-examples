public enum Stance
{
    Free = 0,
    Dodge = 1,
    Bounce = 2,
    Flung = 3,
    Leap = 4,
}

[Flags]
public enum Buttons
{
    None = 0,
    Dodge = 1,
    Throw = 2,
    Special = 4,
}

/// <param name="X">The way to go, -1 to 1.</param>
public readonly record struct Hands(double X, double Z, Buttons Buttons)
{
    public bool Has(Buttons button) => (Buttons & button) != 0;
}

/// <summary>Where a fighter is and what their body does.</summary>
public sealed class Body
{
    public double X, Y, Z, Vx, Vy, Vz;

    /// <summary>The way of the last dodge, or the way down after a leap.</summary>
    public double Dx, Dz;

    public Stance Stance;

    /// <summary>Steps in this stance.</summary>
    public int T;

    /// <summary>Steps until the next dodge.</summary>
    public int Cool;

    /// <summary>In the first moments of a dodge nothing can touch a fighter.</summary>
    public bool IsSlipping => Stance == Stance.Dodge && T <= Mover.SlipSteps;
}

/// <summary>
/// How a fighter moves, step by step. The browser runs the same rules in frontend-node/src/lib/grudge/rules/move.js, so that a key
/// is answered at once. Change both together: MoveTests compares them.
/// </summary>
public static class Mover
{
    public const int Rate = 60;
    public const double Arena = 21;
    public const double BossRadius = 5.2;
    public const double Head = 13;
    public const int DodgeSteps = 26;
    public const int DodgeRest = 44;
    public const int SlipSteps = 20;
    public const int FlungSteps = 120;
    public const int JumpSteps = 32;
    public const int LeapSteps = 104;

    private const double Speed = 8.6;
    private const double Grip = 0.22;
    private const double DodgeSpeed = 17;
    private const double Fall = 26;

    public readonly record struct Place(double X, double Z, double R);

    /// <summary>The lipsticks that people hide behind.</summary>
    public static IReadOnlyList<Place> Pillars { get; } = [.. Enumerable.Range(0, 3).Select(i => new Place(Math.Sin(i * Math.PI * 2 / 3) * 12.5, Math.Cos(i * Math.PI * 2 / 3) * 12.5, 1.6))];

    /// <summary>The powder puffs that throw people into the air.</summary>
    public static IReadOnlyList<Place> Puffs { get; } = [.. Enumerable.Range(0, 3).Select(i => new Place(Math.Sin((i + 0.5) * Math.PI * 2 / 3) * 15, Math.Cos((i + 0.5) * Math.PI * 2 / 3) * 15, 1.9))];

    /// <param name="bossX">Where the boss stands.</param>
    /// <param name="pillars">A bit for each pillar that stands.</param>
    public static void Move(Body b, Hands input, double bossX, double bossZ, int pillars)
    {
        b.T++;

        if (b.Cool > 0)
        {
            b.Cool--;
        }

        var length = Math.Sqrt(input.X * input.X + input.Z * input.Z);
        var ix = length > 1 ? input.X / length : input.X;
        var iz = length > 1 ? input.Z / length : input.Z;

        if (b.Stance == Stance.Free && input.Has(Buttons.Dodge) && b.Cool == 0)
        {
            StartDodge(b, length, ix, iz, bossX, bossZ);
        }

        switch (b.Stance)
        {
            case Stance.Free:
                b.Vx += (ix * Speed - b.Vx) * Grip;
                b.Vz += (iz * Speed - b.Vz) * Grip;
                b.Y = 0;
                break;

            case Stance.Dodge:
                var speed = DodgeSpeed * (1 - 0.55 * b.T / DodgeSteps);
                b.Vx = b.Dx * speed;
                b.Vz = b.Dz * speed;

                if (b.T >= DodgeSteps)
                {
                    b.Stance = Stance.Free;
                }

                break;

            case Stance.Bounce:
                b.Vx += (ix * Speed - b.Vx) * 0.05;
                b.Vz += (iz * Speed - b.Vz) * 0.05;
                b.Vy -= Fall / Rate;
                b.Y += b.Vy / Rate;

                if (b.Y <= 0)
                {
                    Stand(b);
                }

                break;

            case Stance.Flung:
                Tumble(b);
                break;

            case Stance.Leap when b.T <= JumpSteps:
                var left = JumpSteps - b.T + 1;
                (b.Vx, b.Vz) = (0, 0);
                b.X += (bossX - b.X) / left;
                b.Z += (bossZ - b.Z) / left;
                var way = (double)b.T / JumpSteps;
                b.Y = Head * way + 4 * Math.Sin(Math.PI * way);
                return;

            case Stance.Leap when b.T < LeapSteps:
                (b.X, b.Y, b.Z) = (bossX, Head, bossZ);
                return;

            case Stance.Leap:
                b.Stance = Stance.Bounce;
                (b.Vx, b.Vy, b.Vz) = (b.Dx * 11, 7, b.Dz * 11);
                break;
        }

        b.X += b.Vx / Rate;
        b.Z += b.Vz / Rate;
        KeepInside(b, bossX, bossZ, pillars);

        if (b.Stance is Stance.Free or Stance.Dodge && Puffs.Any(p => Far(b.X - p.X, b.Z - p.Z) < p.R))
        {
            b.Stance = Stance.Bounce;
            b.T = 0;
            b.Vy = 17;
            b.Y = 0.01;
        }
    }

    public static double Far(double x, double z) => Math.Sqrt(x * x + z * z);

    private static void StartDodge(Body b, double length, double ix, double iz, double bossX, double bossZ)
    {
        b.Stance = Stance.Dodge;
        b.T = 0;
        b.Cool = DodgeRest;

        if (length > 0.25)
        {
            b.Dx = ix / Math.Min(1, length);
            b.Dz = iz / Math.Min(1, length);
            return;
        }

        // Without a direction it goes away from the boss
        var far = Far(b.X - bossX, b.Z - bossZ) is > 0 and var d ? d : 1;
        b.Dx = (b.X - bossX) / far;
        b.Dz = (b.Z - bossZ) / far;
    }

    private static void Tumble(Body b)
    {
        b.Vy -= Fall / Rate;
        b.Y += b.Vy / Rate;

        if (b.Y <= 0)
        {
            b.Y = 0;
            b.Vy = b.Vy < -3 ? -b.Vy * 0.45 : 0;
            b.Vx *= 0.6;
            b.Vz *= 0.6;
        }

        if (b.T >= FlungSteps)
        {
            Stand(b);
        }
    }

    private static void Stand(Body b)
    {
        b.Stance = Stance.Free;
        b.Y = 0;
        b.Vy = 0;
    }

    private static void KeepInside(Body b, double bossX, double bossZ, int pillars)
    {
        if (b.Y < 7)
        {
            Push(b, bossX, bossZ, BossRadius + 0.5);

            for (var i = 0; i < Pillars.Count; i++)
            {
                if ((pillars & (1 << i)) != 0)
                {
                    Push(b, Pillars[i].X, Pillars[i].Z, Pillars[i].R + 0.45);
                }
            }
        }

        var far = Far(b.X, b.Z);

        if (far > Arena)
        {
            b.X *= Arena / far;
            b.Z *= Arena / far;
        }
    }

    private static void Push(Body b, double x, double z, double r)
    {
        var far = Far(b.X - x, b.Z - z);

        if (far >= r)
        {
            return;
        }

        if (far < 0.001)
        {
            b.X = x + r;
            return;
        }

        b.X = x + (b.X - x) / far * r;
        b.Z = z + (b.Z - z) / far * r;
    }
}
