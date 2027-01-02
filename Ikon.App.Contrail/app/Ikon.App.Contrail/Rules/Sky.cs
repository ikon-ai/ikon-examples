/// <summary>What happened in one tick that the app has to tell somebody.</summary>
public abstract record SkyNews
{
    public sealed record Say(RadioLine Line) : SkyNews;

    /// <summary>The server moved an aeroplane, and its page has to follow.</summary>
    public sealed record Placed(Pilot Pilot) : SkyNews;

    public sealed record Landed(Pilot Pilot, Touchdown Touchdown) : SkyNews;

    public sealed record Finished(Pilot Pilot, JobKind Kind) : SkyNews;

    /// <summary>Something changed that the page shows as text, such as a job.</summary>
    public sealed record Changed(Pilot Pilot) : SkyNews;
}

/// <summary>One sky with everybody in it. All rules about who flies where, may do what and hears what come together here. Not safe for several threads at once: the app holds a lock.</summary>
public sealed partial class Sky(World world, bool isForFriends = false)
{
    private const double QuietAfter = 8;
    private const float FuelMinutes = 14;
    private const float LowFuel = 0.2f;
    private const double InSea = 6.5;
    private const float NearTraffic = 260;
    private const float Overhears = 5200;

    private readonly Dictionary<int, Pilot> _pilots = [];
    private readonly Dictionary<int, (ComputerPilot Pilot, ComputerRounds.Computer Who, Trail Trail)> _computers = [];
    private readonly List<SkyNews> _news = [];
    private double _ticked;

    public World World => world;

    public Tower Tower { get; } = new(world);

    public Weather Weather { get; private set; } = Weather.At(0);

    public Wildlife Life { get; private set; } = Wildlife.At(0, world);

    public IReadOnlyCollection<Pilot> Pilots => _pilots.Values;

    public IEnumerable<(int Id, ComputerPilot Pilot, ComputerRounds.Computer Who, Trail Trail)> Computers => _computers.Select(c => (c.Key, c.Value.Pilot, c.Value.Who, c.Value.Trail));

    // Somebody whose page sleeps or has lost its connection may come back, and until then nobody meets them
    private IEnumerable<Pilot> Here => _pilots.Values.Where(IsHere);

    private bool IsHere(Pilot pilot) => _ticked - pilot.Fix.At < QuietAfter;

    public Pilot? Find(int id) => _pilots.GetValueOrDefault(id);

    // ---------- coming and going ----------

    /// <summary>Puts somebody into the air: beside a friend, or at the place where a day begins.</summary>
    public Pilot Join(int id, string userId, string name, int color, DateTimeOffset dawn, double now, Pilot? friend = null)
    {
        var pilot = new Pilot(id, userId, name, color, friend?.Dawn ?? dawn, now, StandingOf(userId, now), new Trail());
        _pilots[id] = pilot;
        pilot.Last["offer"] = now;

        if (friend == null || !PlaceBeside(pilot, friend, now))
        {
            // Everybody who starts at the same moment starts a little apart
            var side = (_pilots.Count % 7 - 3) * 45;
            var (x, z) = Geo.Ahead(Start.X, Start.Z, Start.Yaw + 90, side);
            Place(pilot, Start with { At = now, X = x, Z = z, Y = Start.Y + _pilots.Count % 3 * 18 });
        }

        return pilot;
    }

    /// <summary>Called when a page has loaded. Places its pilot beside the friend again, because the friend has flown on meanwhile.</summary>
    public void Opened(Pilot pilot, double now)
    {
        if (!pilot.HasFlown && pilot.Friend is { } id && Find(id) is { } friend)
        {
            PlaceBeside(pilot, friend, now);
        }
    }

    private bool PlaceBeside(Pilot pilot, Pilot friend, double now)
    {
        pilot.Friend = friend.Id;

        if (friend.Fix is not { IsOnGround: false, IsInSea: false } with)
        {
            return false;
        }

        var (x, z) = Geo.Ahead(with.X, with.Z, with.Yaw + 110, 40);
        Place(pilot, new Fix(now, x, MathF.Max(with.Y, world.Ground(x, z) + 90), z, with.Yaw, 0, 0, MathF.Max(with.Speed, 40), 0, 0.6f, FixFlags.Trail));
        return true;
    }

    /// <summary>Where a flight begins, with the sun, the main island and the lighthouse ahead.</summary>
    public static Fix Start { get; } = new(0, -3300, 330, 2050, 62, 0, 0, 46, 0, 0.6f, FixFlags.Trail);

    public void Leave(int id)
    {
        Tower.Leave(id);

        if (_pilots.Remove(id, out var pilot))
        {
            pilot.Job?.Crew.Remove(id);
        }
    }

    private void Place(Pilot pilot, Fix fix)
    {
        pilot.Placing++;
        pilot.Fix = fix;
        pilot.HasFlown = false;
        pilot.Trail.Break();
        pilot.Wheels.Reset(fix.IsOnGround);
        _news.Add(new SkyNews.Placed(pilot));
    }

    /// <summary>A page says where its aeroplane is.</summary>
    public void Hear(int id, int placing, Fix fix)
    {
        if (Find(id) is not { } pilot || placing != pilot.Placing || !FlightRules.CouldFly(pilot.HasFlown ? pilot.Fix : pilot.Fix with { At = fix.At - 2 }, fix))
        {
            return;
        }

        // Without fuel there is no engine, whatever the page says
        fix = pilot.Fuel <= 0 ? fix with { Throttle = 0 } : fix;
        var wasWaving = pilot.Fix.Flags.HasFlag(FixFlags.Wave);
        pilot.Fix = fix;
        pilot.HasFlown = true;
        pilot.Trail.Watch(fix);

        if (pilot.Wheels.Watch(fix, world) is { } touchdown)
        {
            Land(pilot, touchdown);
        }

        if (fix.Flags.HasFlag(FixFlags.Wave) && !wasWaving)
        {
            Wave(pilot);
        }
    }

    // ---------- one tick ----------

    public IReadOnlyList<SkyNews> Tick(double now, double worldSeconds, DateTimeOffset clock)
    {
        var dt = _ticked == 0 ? 0 : Math.Clamp(now - _ticked, 0, 1);
        _ticked = now;
        Weather = Weather.At(worldSeconds);
        Life = Wildlife.At(worldSeconds, world);
        FlyComputers(now);

        // A page that sleeps flies nowhere: it uses no fuel and is told nothing until it sends a place again
        foreach (var pilot in Here.ToList())
        {
            UseFuel(pilot, (float)dt, now);
            FloatInSea(pilot, now);
            TalkDown(pilot, now);
            WatchJob(pilot, now, clock);
            WatchTraffic(pilot, now);
            Accompany(pilot, now, clock);
        }

        foreach (var (id, airfield) in Tower.Free(now, OnRunway))
        {
            if (Find(id) is { } next && IsHere(next))
            {
                ClearFor(next, airfield, now, "yourturn");
            }
            else
            {
                Tower.Leave(id);
            }
        }

        SkyNews[] news = [.. _news];
        _news.Clear();
        return news;
    }

    private void Say(Pilot to, string phrase, double now, Urgency urgency = Urgency.ToYou, double goodFor = 12, string? speaker = null, params (string Slot, Word Word)[] words)
    {
        var all = words.ToDictionary(w => w.Slot, w => w.Word);
        all.TryAdd("name", new Word.Name(to.Name));
        _news.Add(new SkyNews.Say(new RadioLine(to.Id, phrase, all, urgency, now, goodFor, speaker)));
    }

    public IReadOnlyCollection<int> OnRunway(Airfield airfield) =>
    [
        .. Here.Where(p => p.Fix.IsOnGround && airfield.IsOnRunway(p.Fix.X, p.Fix.Z)).Select(p => p.Id),
        .. _computers.Where(c => c.Value.Pilot.Fix.IsOnGround && airfield.IsOnRunway(c.Value.Pilot.Fix.X, c.Value.Pilot.Fix.Z)).Select(c => c.Key),
    ];

    public string NameOf(int id) => Find(id)?.Name ?? (_computers.TryGetValue(id, out var computer) ? computer.Who.Name : "");

    // ---------- fuel, sea and landings ----------

    private void UseFuel(Pilot pilot, float dt, double now)
    {
        var fix = pilot.Fix;

        if (fix.IsOnGround && fix.Speed < 4)
        {
            var before = pilot.Fuel;
            var airfield = world.Airfields.FirstOrDefault(a => a.IsOnRunway(fix.X, fix.Z, 40));

            if (airfield == null && before > 0.02f)
            {
                return;
            }

            // Away from an airfield somebody comes with a can
            pilot.Fuel = MathF.Min(1, before + dt * (airfield == null ? 0.05f : 0.13f));

            if (before < 0.99f && pilot.Fuel >= 0.99f && airfield != null)
            {
                Say(pilot, "fuel.full", now, Urgency.Tip);
            }

            return;
        }

        pilot.Fuel = MathF.Max(0, pilot.Fuel - dt * (0.35f + 0.65f * fix.Throttle) / (FuelMinutes * 60) * (fix.IsInSea ? 0 : 1));

        if (pilot.Fuel < LowFuel && !fix.IsInSea && pilot.IsTime("fuel", now, pilot.Fuel <= 0 ? 45 : 100))
        {
            var near = world.Nearest(fix.X, fix.Z);
            var heading = Geo.Bearing(fix.X, fix.Z, near.X, near.Z);
            Say(pilot, pilot.Fuel <= 0 ? "fuel.empty" : "fuel.low", now, goodFor: 15, words: [("place", Word.Of(near)), ("heading", new Word.Heading(heading)), ("turn", Word.Turn(Geo.Turn(fix.Yaw, heading)))]);
        }
    }

    /// <summary>Whole minutes of fuel at the speed of now.</summary>
    public static int MinutesOfFuel(Pilot pilot) => (int)MathF.Round(pilot.Fuel * FuelMinutes / (0.35f + 0.65f * MathF.Max(0.5f, pilot.Fix.Throttle)));

    /// <summary>A boat comes, and the aeroplane is back on a runway.</summary>
    private void FloatInSea(Pilot pilot, double now)
    {
        if (!pilot.Fix.IsInSea)
        {
            pilot.Last.Remove("swim");
            return;
        }

        if (!pilot.Last.TryGetValue("swim", out var since))
        {
            pilot.Last["swim"] = now;
            Quit(pilot);
            Say(pilot, "swim", now, Urgency.Now);
            return;
        }

        if (now - since < InSea)
        {
            return;
        }

        var home = world.Nearest(pilot.Fix.X, pilot.Fix.Z);
        var landing = new Landing(home, home.Heading);
        var (x, z) = Geo.Ahead(landing.Threshold.X, landing.Threshold.Z, home.Heading, 40);
        pilot.Fuel = MathF.Max(pilot.Fuel, 0.6f);
        pilot.Last.Remove("swim");
        Place(pilot, new Fix(now, x, home.Height, z, home.Heading, 0, 0, 0, 0, 0, FixFlags.Ground | FixFlags.Trail));
        Say(pilot, "dry", now, words: [("place", Word.Of(home))]);
    }

    private void Land(Pilot pilot, Touchdown touchdown)
    {
        var now = pilot.Fix.At;
        var wasCleared = pilot.Coach?.Landing.Airfield == touchdown.Airfield && touchdown.Airfield != null;
        Quit(pilot);
        _news.Add(new SkyNews.Landed(pilot, touchdown));

        if (touchdown.Airfield is not { } airfield)
        {
            Say(pilot, "land.meadow", now);
            return;
        }

        if (pilot.Guide == airfield.Id)
        {
            pilot.Guide = null;
        }

        Say(pilot, $"land.{touchdown.Grade.ToString().ToLowerInvariant()}", now, words: [("place", Word.Of(airfield))]);

        if (!wasCleared && pilot.IsTime("unasked", now, 300))
        {
            Say(pilot, "land.unasked", now, Urgency.Tip);
        }

        if (pilot.Job is { } job)
        {
            Progress(pilot, job, job.Stopped(airfield), now);
        }
    }

    /// <summary>Ends a talk-down and gives the runway back.</summary>
    public void Quit(Pilot pilot)
    {
        pilot.Coach = null;
        pilot.WaitsToTakeOff = false;
        Tower.Leave(pilot.Id);
        _news.Add(new SkyNews.Changed(pilot));
    }

    // ---------- where everybody is and goes ----------

    public IEnumerable<(int Id, Fix Fix)> Everybody() => Here.Select(p => (p.Id, p.Fix)).Concat(_computers.Select(c => (c.Key, c.Value.Pilot.Fix)));

    /// <summary>What the instruments point at: the job, the runway or the place that the controller shows the way to.</summary>
    public Goal? GoalOf(Pilot pilot)
    {
        if (pilot.Coach is { } coach)
        {
            var field = coach.Landing.Airfield;
            return new Goal(field.Id, field.X, field.Height, field.Z);
        }

        if (pilot.Guide is not { } guide)
        {
            return pilot.Job?.Next(pilot.Fix, Life);
        }

        if (int.TryParse(guide, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var other))
        {
            return Everybody().Where(e => e.Id == other).Select(e => new Goal(guide, e.Fix.X, e.Fix.Y, e.Fix.Z)).FirstOrDefault();
        }

        return guide switch
        {
            "balloon" => new Goal(guide, Life.BalloonX, Life.BalloonY, Life.BalloonZ),
            "whales" => new Goal(guide, Life.WhalesX, 0, Life.WhalesZ),
            _ when world.Airfield(guide) is { } a => new Goal(guide, a.X, a.Height, a.Z),
            _ when world.Place(guide) is { } p => new Goal(guide, p.X, p.Height, p.Z),
            _ => null,
        };
    }

    /// <summary>What a goal is called for one pilot.</summary>
    public Word WordFor(Pilot viewer, string goal) =>
        int.TryParse(goal, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id) ? new Word.Name(NameFor(viewer, id))
        : world.Airfield(goal) is { } a ? Word.Of(a)
        : world.Place(goal) is { } p ? Word.Of(p)
        : new Word.Term($"place.{goal}");
}
