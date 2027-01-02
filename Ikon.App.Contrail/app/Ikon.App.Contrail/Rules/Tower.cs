/// <summary>A way to land at an airfield.</summary>
/// <param name="Heading">The way the aeroplane flies when it lands.</param>
public sealed record Landing(Airfield Airfield, float Heading)
{
    /// <summary>The end of the runway that comes first.</summary>
    public (float X, float Z) Threshold => Geo.Ahead(Airfield.X, Airfield.Z, Heading, -Airfield.Length / 2);

    /// <summary>Where the straight way down begins.</summary>
    public (float X, float Z) Gate => Geo.Ahead(Airfield.X, Airfield.Z, Heading, -Airfield.Length / 2 - Approach.GateDistance);
}

/// <summary>Somebody who has a runway.</summary>
public sealed record Slot(int Pilot, bool IsComputer, Landing? Landing, double Until);

/// <summary>What the tower answers to somebody who asks for a runway.</summary>
/// <param name="Landing">The way to land, or null when they have to wait.</param>
/// <param name="Blocker">Who has the runway now.</param>
/// <param name="SentAround">A computer pilot who gives way.</param>
public sealed record Answer(Landing? Landing, int? Blocker = null, int? SentAround = null);

/// <summary>Who may use which runway. One aeroplane at a time has a runway, and people go before computer pilots.</summary>
public sealed class Tower(World world)
{
    /// <summary>How long a runway is kept for somebody who is no longer heard of, in seconds.</summary>
    public const double KeptFor = 240;

    // A wind that is weaker than this doesn't say which way to land
    private const float WeakWind = 4.5f;

    private readonly Dictionary<string, Slot> _slots = [];
    private readonly Dictionary<string, List<int>> _queues = world.Airfields.ToDictionary(a => a.Id, _ => new List<int>());

    public Slot? HolderOf(string airfield) => _slots.GetValueOrDefault(airfield);

    public (Airfield Airfield, Slot Slot)? HeldBy(int pilot)
    {
        foreach (var (id, slot) in _slots)
        {
            if (slot.Pilot == pilot)
            {
                return (world.Airfield(id)!, slot);
            }
        }

        return null;
    }

    public string? WaitsFor(int pilot) => _queues.FirstOrDefault(q => q.Value.Contains(pilot)).Key;

    /// <summary>Into the wind when there is some, and else the shorter way for this pilot.</summary>
    public static Landing WayTo(Airfield airfield, Fix fix, Weather weather)
    {
        Landing[] ways = [new(airfield, airfield.Heading), new(airfield, Geo.Whole(airfield.Heading + 180))];
        return ways.MinBy(way =>
        {
            var (x, z) = way.Gate;
            var against = MathF.Cos(Geo.Turn(way.Heading, weather.WindFrom) * MathF.PI / 180) * weather.WindSpeed;
            var turn = MathF.Abs(Geo.Turn(Geo.Bearing(fix.X, fix.Z, x, z), way.Heading));
            return fix.DistanceTo(x, z) + turn * 8 - (against > WeakWind || against < -WeakWind ? against * 900 : 0);
        })!;
    }

    /// <summary>Somebody asks to land, or to take off when they are on the ground.</summary>
    /// <param name="onRunway">Everybody who stands or rolls on this runway.</param>
    public Answer Ask(int pilot, bool isComputer, Airfield airfield, Fix fix, Weather weather, IReadOnlyCollection<int> onRunway, double now)
    {
        var holder = HolderOf(airfield.Id);
        var other = onRunway.Where(p => p != pilot).Cast<int?>().FirstOrDefault();

        if (other == null && holder is { } slot && slot.Pilot != pilot)
        {
            if (!slot.IsComputer || isComputer)
            {
                other = slot.Pilot;
            }
            else
            {
                return Give(pilot, isComputer, airfield, fix, weather, now) with { SentAround = slot.Pilot };
            }
        }

        if (other == null)
        {
            return Give(pilot, isComputer, airfield, fix, weather, now);
        }

        if (!isComputer && !_queues[airfield.Id].Contains(pilot))
        {
            Leave(pilot);
            _queues[airfield.Id].Add(pilot);
        }

        return new Answer(null, other);
    }

    private Answer Give(int pilot, bool isComputer, Airfield airfield, Fix fix, Weather weather, double now)
    {
        Leave(pilot);
        var landing = WayTo(airfield, fix, weather);
        _slots[airfield.Id] = new Slot(pilot, isComputer, fix.IsOnGround ? null : landing, now + KeptFor);
        return new Answer(landing);
    }

    /// <summary>Somebody is still on their way down, so the runway stays theirs.</summary>
    public void Keep(int pilot, double now)
    {
        foreach (var (id, slot) in _slots.Where(s => s.Value.Pilot == pilot).ToList())
        {
            _slots[id] = slot with { Until = now + KeptFor };
        }
    }

    /// <summary>Gives back a runway and a place in a queue.</summary>
    public void Leave(int pilot)
    {
        foreach (var id in _slots.Where(s => s.Value.Pilot == pilot).Select(s => s.Key).ToList())
        {
            _slots.Remove(id);
        }

        foreach (var queue in _queues.Values)
        {
            queue.Remove(pilot);
        }
    }

    /// <summary>Takes runways back that were kept too long, and says who may ask again because their runway is free.</summary>
    public IReadOnlyList<(int Pilot, Airfield Airfield)> Free(double now, Func<Airfield, IReadOnlyCollection<int>> onRunway)
    {
        List<(int, Airfield)> next = [];

        foreach (var airfield in world.Airfields)
        {
            if (HolderOf(airfield.Id) is { } slot && slot.Until < now)
            {
                _slots.Remove(airfield.Id);
            }

            if (_queues[airfield.Id].Count > 0 && HolderOf(airfield.Id) is null or { IsComputer: true } && onRunway(airfield).Count == 0)
            {
                next.Add((_queues[airfield.Id][0], airfield));
            }
        }

        return next.Where(n => _queues[n.Item2.Id].Count > 0).ToList();
    }
}
