/// <summary>One person in the sky, with what the rules know about them.</summary>
public sealed class Pilot(int id, string userId, string name, int color, DateTimeOffset dawn, double joinedAt, Standing standing, Trail trail)
{
    public int Id => id;

    public string UserId => userId;

    public string Name { get; set; } = name;

    public int Color => color;

    /// <summary>When this pilot's day began.</summary>
    public DateTimeOffset Dawn => dawn;

    public double JoinedAt => joinedAt;

    public Fix Fix { get; set; }

    /// <summary>How often the server has placed this aeroplane. Poses that follow an earlier placing are ignored.</summary>
    public int Placing { get; set; }

    /// <summary>0 to 1.</summary>
    public float Fuel { get; set; } = 1;

    /// <summary>Whose link this pilot came by.</summary>
    public int? Friend { get; set; }

    public Trail Trail => trail;

    /// <summary>What strangers see of the trail.</summary>
    public TrailWatch Watch { get; } = new(trail, standing);

    public Standing Standing => standing;

    public Wheels Wheels { get; } = new();

    public Coach? Coach { get; set; }

    /// <summary>Stands in a queue for a runway to take off from. Once in the air without it, they need no runway.</summary>
    public bool WaitsToTakeOff { get; set; }

    public Job? Job { get; set; }

    /// <summary>The job that the controller has offered and that waits for a yes.</summary>
    public JobKind? Offer { get; set; }

    public HashSet<JobKind> Had { get; } = [];

    /// <summary>Where the controller shows the way to: a place, an airfield, "balloon", "whales", or the id of another pilot.</summary>
    public string? Guide { get; set; }

    /// <summary>When things happened last, by name, so that nothing is said twice in a row.</summary>
    public Dictionary<string, double> Last { get; } = [];

    /// <summary>Whether enough time has passed since this happened last. If so, now counts as the last time.</summary>
    public bool IsTime(string what, double now, double between)
    {
        if (Last.TryGetValue(what, out var last) && now - last < between)
        {
            return false;
        }

        Last[what] = now;
        return true;
    }

    /// <summary>Whether the page has sent a place since the server last placed the aeroplane.</summary>
    public bool HasFlown { get; set; }
}
