/// <summary>One thing on a computer pilot's way.</summary>
/// <param name="LandAt">An airfield to land at. Without it, the point is flown through.</param>
/// <param name="HasTrail">Off between two parts of a drawing.</param>
public sealed record Leg(float X, float Z, float Height, string? LandAt = null, bool HasTrail = true);

public enum FlightNews
{
    None,
    Inbound,
    Landed,
    TookOff,
}

/// <summary>An aeroplane that the computer flies, and that says so. It flies its round, asks for the runway like everybody else and gives way to people.</summary>
public sealed class ComputerPilot
{
    private const float Cruise = 41;
    private const float TurnRate = 14;
    private const float AskAt = 3600;
    private const double Stands = 9;

    private enum Doing
    {
        Flying,
        Circling,
        Landing,
        Rolling,
        Standing,
        Leaving,
    }

    private readonly World _world;
    private readonly IReadOnlyList<Leg> _round;
    private int _leg;
    private Doing _doing = Doing.Flying;
    private Landing? _landing;
    private bool _isFinal;
    private double _since;
    private double _waveUntil;
    private float _turning;
    private double _lookedAt = double.MinValue;
    private float _hills;

    public ComputerPilot(string name, World world, IReadOnlyList<Leg> round, int start, double now)
    {
        (Name, _world, _round, _leg) = (name, world, round, start % round.Count);
        var (from, to) = (_round[(_leg + _round.Count - 1) % _round.Count], _round[_leg]);
        Fix = new Fix(now, from.X, Safe(from.X, from.Z, from.Height), from.Z, Geo.Bearing(from.X, from.Z, to.X, to.Z), 0, 0, Cruise, 0, 0.6f, FixFlags.Trail);
    }

    public string Name { get; }

    public Fix Fix { get; private set; }

    /// <summary>Where it wants to land, when it asks or waits.</summary>
    public Airfield? Wants => _world.Airfield(_round[_leg].LandAt);

    public bool IsWaiting => _doing == Doing.Circling;

    public bool IsLanding => _doing == Doing.Landing;

    public void Clear(Landing landing) => (_landing, _doing, _isFinal) = (landing, Doing.Landing, false);

    /// <summary>Has to wait, or gives its runway to somebody else.</summary>
    public void Wait(double now)
    {
        if (_doing is Doing.Flying or Doing.Circling or Doing.Landing)
        {
            (_doing, _landing, _since) = (Doing.Circling, null, now);
        }
    }

    public void WaveBack(double now) => _waveUntil = now + 2.2;

    private float Safe(float x, float z, float height) => MathF.Max(height, _world.Ground(x, z) + 110);

    /// <summary>A height that keeps clear of the ground on the next kilometres.</summary>
    private float Clear(float height)
    {
        if (Fix.At >= _lookedAt + 1)
        {
            (_lookedAt, _hills) = (Fix.At, 0);

            // Also beside the way, where a turn may lead
            foreach (var beside in (ReadOnlySpan<float>)[0, -40, 40])
            {
                for (var ahead = 0; ahead <= 3000; ahead += 300)
                {
                    var (x, z) = Geo.Ahead(Fix.X, Fix.Z, Fix.Yaw + beside, ahead);
                    _hills = MathF.Max(_hills, Safe(x, z, 0) - ahead * 0.1f);
                }
            }
        }

        return MathF.Max(height, _hills);
    }

    public FlightNews Move(double now)
    {
        var dt = (float)Math.Clamp(now - Fix.At, 0, 0.5);
        var news = FlightNews.None;

        switch (_doing)
        {
            case Doing.Flying:
                var leg = _round[_leg];

                if (leg.LandAt != null && Fix.DistanceTo(leg.X, leg.Z) < AskAt)
                {
                    news = FlightNews.Inbound;
                    Wait(now);
                    break;
                }

                // A point that slipped past beside the wing counts too, or it would be circled for ever
                var away = Fix.DistanceTo(leg.X, leg.Z);
                var isBeside = MathF.Abs(Geo.Turn(Fix.Yaw, Geo.Bearing(Fix.X, Fix.Z, leg.X, leg.Z))) > 75;

                if (leg.LandAt == null && (away < 130 || away < 420 && isBeside))
                {
                    Next();
                }

                Fly(now, dt, Geo.Bearing(Fix.X, Fix.Z, leg.X, leg.Z), Clear(leg.Height), Cruise);
                break;

            case Doing.Circling:
                // Around the airfield, on a wide ring
                var field = Wants!;
                var out_ = Geo.Bearing(field.X, field.Z, Fix.X, Fix.Z);
                var (rx, rz) = Geo.Ahead(field.X, field.Z, out_ + 25, 1900);
                Fly(now, dt, Geo.Bearing(Fix.X, Fix.Z, rx, rz), Clear(field.Height + 300), Cruise);
                break;

            case Doing.Landing:
                news = Land(now, dt);
                break;

            case Doing.Rolling:
                Roll(now, dt, MathF.Max(0, Fix.Speed - 5 * dt));

                if (Fix.Speed <= 0)
                {
                    (_doing, _since) = (Doing.Standing, now);
                }

                break;

            case Doing.Standing:
                Roll(now, dt, 0);

                if (now - _since > Stands)
                {
                    (_doing, _landing) = (Doing.Leaving, new Landing(Wants!, Fix.Yaw));
                    news = FlightNews.TookOff;
                }

                break;

            case Doing.Leaving:
                if (Fix.IsOnGround && Fix.Speed < 33)
                {
                    Roll(now, dt, Fix.Speed + 4.5f * dt);
                    break;
                }

                Fly(now, dt, Fix.Yaw, Fix.Y + 60, 38, straight: true);

                if (Fix.Y > _landing!.Airfield.Height + 90)
                {
                    (_doing, _landing) = (Doing.Flying, null);
                    Next();
                }

                break;
        }

        return news;
    }

    private void Next() => _leg = (_leg + 1) % _round.Count;

    private FlightNews Land(double now, float dt)
    {
        var landing = _landing!;
        var (along, beside) = landing.Airfield.From(Fix.X, Fix.Z, landing.Heading);
        var toGo = -along - landing.Airfield.Length / 2;
        var step = Approach.Next(Fix, landing, _isFinal);
        _isFinal = _isFinal || step.IsFinal;

        if (!_isFinal)
        {
            Fly(now, dt, step.Heading, Clear(landing.Airfield.Height + 190), Cruise);
            return FlightNews.None;
        }

        var height = landing.Airfield.Height + MathF.Max(0, toGo + 60) * 0.085f;
        Fly(now, dt, Geo.Whole(landing.Heading - Math.Clamp(beside * 0.35f, -35, 35)), height, toGo < 700 ? 33 : 38, isLanding: true);

        if (Fix.Y > landing.Airfield.Height + 0.6f || toGo > 0)
        {
            return FlightNews.None;
        }

        _doing = Doing.Rolling;
        Fix = Fix with { Yaw = landing.Heading };
        return FlightNews.Landed;
    }

    private void Fly(double now, float dt, float heading, float height, float speed, bool straight = false, bool isLanding = false)
    {
        var turn = straight ? 0 : Math.Clamp(Geo.Turn(Fix.Yaw, heading) * 0.8f, -TurnRate, TurnRate);
        _turning += (turn - _turning) * MathF.Min(1, dt * 1.6f);
        var climb = Math.Clamp((height - Fix.Y) * 0.5f, isLanding ? -7 : -5, 9);
        climb = Fix.Climb + (climb - Fix.Climb) * MathF.Min(1, dt * 1.5f);
        var fast = Fix.Speed + Math.Clamp(speed - Fix.Speed, -2 * dt, 3 * dt);
        var yaw = Geo.Whole(Fix.Yaw + _turning * dt);
        var (x, z) = Geo.Ahead(Fix.X, Fix.Z, yaw, fast * dt);
        var isWaving = now < _waveUntil;
        var flags = (_round[_leg].HasTrail && !isLanding && Fix.Y > _world.Ground(x, z) + 40 ? FixFlags.Trail : FixFlags.None) | (isWaving ? FixFlags.Wave : FixFlags.None);
        var roll = _turning * 2.6f + (isWaving ? 28 * (float)Math.Sin((_waveUntil - now) * 8) : 0);
        Fix = new Fix(now, x, Fix.Y + climb * dt, z, yaw, climb * 1.3f, roll, fast, climb, 0.6f, flags);
    }

    private void Roll(double now, float dt, float speed)
    {
        var (x, z) = Geo.Ahead(Fix.X, Fix.Z, Fix.Yaw, speed * dt);
        Fix = new Fix(now, x, Wants!.Height, z, Fix.Yaw, 0, 0, speed, 0, _doing == Doing.Leaving ? 1 : 0.1f, FixFlags.Ground);
    }
}
