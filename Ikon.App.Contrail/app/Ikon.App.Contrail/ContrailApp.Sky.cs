/// <summary>The sky on the move: poses come in, are checked, and go out to everybody. Nothing here waits for the AI.</summary>
public partial class ContrailApp
{
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(1.0 / 12);
    private const int BeatsPerCockpit = 6;
    private const int BeatsPerWorld = 12;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly ConcurrentDictionary<int, Fix> _placedAt = new();

    // The pages that have the trails of the sky and get what is released of them later
    private readonly ConcurrentDictionary<int, bool> _hasTrails = new();

    /// <summary>Seconds on this server's clock.</summary>
    private double Now => _clock.Elapsed.TotalSeconds;

    // Goes on when the server starts again, so that the weather does too
    private static double WorldSeconds => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0 % 864000;

    private void ListenToPages()
    {
        app.OnMessage<PlanePose>(async (pose, client) =>
        {
            var fix = new Fix(Now, pose.X, pose.Y, pose.Z, pose.Yaw, pose.Pitch, pose.Roll, pose.Speed, pose.Climb, pose.Throttle, (FixFlags)(pose.Flags & (int)FixFlags.FromPage));

            lock (_gate)
            {
                _sky.Hear(client, pose.Placing, fix);
            }
        });
    }

    /// <summary>A page can receive messages now: it gets the trails that are in the sky already.</summary>
    private async Task PageOpenAsync()
    {
        var client = ReactiveScope.ClientId;
        List<SkyTrail> trails = [];

        // The page empties its sky first, so that a part released while this runs is not lost
        await app.SendMessageAsync(new SkyTrail { IsFirst = true, Points = [] }, client);

        lock (_gate)
        {
            var now = Now;

            if (_sky.Find(client) is { } me)
            {
                _sky.Opened(me, now);

                // The page's own trail is among them, after a reconnect
                foreach (var pilot in _sky.Pilots)
                {
                    trails.AddRange(_sky.SeenBy(me, pilot, now).Select(s => new SkyTrail { Pilot = pilot.Id, Color = pilot.Color, Points = Pack(s, now) }));
                }

                _hasTrails[client] = true;
            }

            foreach (var computer in _sky.Computers)
            {
                trails.AddRange(computer.Trail.Strokes(now).Select(s => new SkyTrail { Pilot = computer.Id, Color = ColorOfComputer(computer.Id), Points = Pack(s, now) }));
            }
        }

        foreach (var trail in trails)
        {
            await app.SendMessageAsync(trail, client);
        }

        lock (_gate)
        {
            // They may have left meanwhile
            if (_sky.Find(client) == null)
            {
                return;
            }

            _isOpen[client] = true;
        }

        await SendDrawingsAsync(client);
    }

    /// <summary>The parts of trails that were held back and may be seen now, for each page that draws that pilot's trail. Under the lock.</summary>
    private List<(int Client, SkyTrail Trail)> Released(double now)
    {
        List<(int, SkyTrail)> all = [];

        foreach (var (pilot, strokes) in _sky.TrailsReleased(now))
        {
            var trails = strokes.Select(s => new SkyTrail { Pilot = pilot.Id, Color = pilot.Color, Points = Pack(s, now) }).ToList();
            all.AddRange(_sky.Pilots.Where(viewer => _hasTrails.ContainsKey(viewer.Id) && _sky.Follows(viewer, pilot)).SelectMany(viewer => trails.Select(t => (viewer.Id, t))));
        }

        return all;
    }

    private async Task SendAsync(List<(int Client, SkyTrail Trail)> trails)
    {
        foreach (var (client, trail) in trails)
        {
            await app.SendMessageAsync(trail, client);
        }
    }

    private static int ColorOfComputer(int id) => 3 - id * 2;

    private static byte[] Pack(IReadOnlyList<Dot> stroke, double now)
    {
        var bytes = new byte[stroke.Count * 8];

        for (var i = 0; i < stroke.Count; i++)
        {
            var at = bytes.AsSpan(i * 8);
            FlightRules.PackPlace(at, stroke[i].X, stroke[i].Y, stroke[i].Z);
            BinaryPrimitives.WriteUInt16LittleEndian(at[6..], (ushort)Math.Clamp((now - stroke[i].At) * 10, 0, ushort.MaxValue));
        }

        return bytes;
    }

    private async Task RunSkyAsync()
    {
        using var timer = new PeriodicTimer(Beat);
        var beat = 0;

        while (await timer.WaitForNextTickAsync(app.StoppingToken))
        {
            beat++;

            try
            {
                await BeatAsync(beat);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log.Instance.Error($"A tick failed in sky {app.SessionIdentity.Sky}: {e}");
            }
        }
    }

    private async Task BeatAsync(int beat)
    {
        SkyPlanes planes;
        List<(int Client, Cockpit Cockpit)> cockpits = [];
        SkyWorld? world = null;
        IReadOnlyList<SkyNews> news;
        List<int> pages;
        IReadOnlyList<(Pilot Pilot, TrailLook Look)> looks = [];
        List<(int Client, SkyTrail Trail)> released = [];

        lock (_gate)
        {
            if (_sky.Pilots.Count == 0)
            {
                return;
            }

            var now = Now;
            news = _sky.Tick(now, WorldSeconds, DateTimeOffset.UtcNow);
            pages = [.. _sky.Pilots.Select(p => p.Id)];
            planes = PackPlanes(now);

            foreach (var placed in news.OfType<SkyNews.Placed>())
            {
                _placedAt[placed.Pilot.Id] = placed.Pilot.Fix;
            }

            foreach (var pilot in news.Select(n => n switch
                     {
                         SkyNews.Placed p => p.Pilot,
                         SkyNews.Changed c => c.Pilot,
                         SkyNews.Finished f => f.Pilot,
                         _ => null,
                     }).OfType<Pilot>().Distinct())
            {
                Show(pilot);
            }

            if (beat % BeatsPerCockpit == 0)
            {
                cockpits = [.. _sky.Pilots.Select(p => (p.Id, CockpitOf(p)))];
            }

            if (beat % BeatsPerWorld == 0)
            {
                world = WorldNow();
                ShowPeople();
                looks = _sky.TrailsToCheck(now);

                // Somebody has left a drawing and flies on, and the way since then is only a way
                released = Released(now);
            }
        }

        foreach (var (pilot, look) in looks)
        {
            CheckTrailAsync(pilot, look).ObserveInBackground();
        }

        foreach (var item in news)
        {
            switch (item)
            {
                case SkyNews.Say say:
                    Broadcast(say.Line);
                    break;
                case SkyNews.Landed landed:
                    CountLanding(landed.Pilot, landed.Touchdown);
                    break;
                case SkyNews.Finished finished:
                    CountJob(finished.Pilot, finished.Kind);
                    break;
            }
        }

        await app.SendMessageAsync(planes, pages);

        foreach (var (client, cockpit) in cockpits)
        {
            await app.SendMessageAsync(cockpit, client);
        }

        if (world != null)
        {
            await app.SendMessageAsync(world, pages);
        }

        await SendAsync(released);
    }

    private SkyPlanes PackPlanes(double now)
    {
        var all = _sky.Shown(now).ToList();
        var bytes = new byte[all.Count * FlightRules.PackedSize];

        for (var i = 0; i < all.Count; i++)
        {
            FlightRules.Pack(bytes.AsSpan(i * FlightRules.PackedSize), all[i].Id, all[i].Fix);
        }

        return new SkyPlanes { Time = (int)(now * 1000), Planes = bytes };
    }

    private Cockpit CockpitOf(Pilot pilot)
    {
        var goal = _sky.GoalOf(pilot);
        return new Cockpit
        {
            Fuel = pilot.Fuel,
            Hour = (float)Day.Hour(pilot.Dawn, DateTimeOffset.UtcNow),
            Target = goal == null ? "" : _phrases[Languages.English].Fill("{place}", new Dictionary<string, Word> { ["place"] = _sky.WordFor(pilot, goal.PlaceId) }).Shown,
            TargetX = goal?.X ?? 0,
            TargetY = goal?.Y ?? 0,
            TargetZ = goal?.Z ?? 0,
            Runway = pilot.Coach?.Landing.Airfield.Id ?? "",
            RunwayYaw = pilot.Coach?.Landing.Heading ?? 0,
        };
    }

    private SkyWorld WorldNow()
    {
        var (weather, life) = (_sky.Weather, _sky.Life);
        var seconds = (float)(WorldSeconds % 7200);
        return new SkyWorld
        {
            WindFrom = weather.WindFrom,
            WindSpeed = weather.WindSpeed,
            Clouds = weather.Clouds,
            DriftX = seconds * 3.4f,
            DriftZ = seconds * -1.6f,
            ShowerX = weather.ShowerX,
            ShowerZ = weather.ShowerZ,
            Rain = weather.Rain,
            BalloonX = life.BalloonX,
            BalloonY = life.BalloonY,
            BalloonZ = life.BalloonZ,
            WhalesX = life.WhalesX,
            WhalesZ = life.WhalesZ,
            WhalesYaw = life.WhalesYaw,
            WhalesUp = (float)life.WhalesUp,
        };
    }
}
