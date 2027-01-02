/// <summary>A track with the people on it, and the race they are in. In a room everybody shares one. Without a room, each window has its own.</summary>
public sealed class Paddock(Road road)
{
    // A server that was busy catches up by at most this many steps
    private const int MostSteps = 30;

    /// <summary>A lap that is going on.</summary>
    private sealed class Lap
    {
        public List<byte> Path { get; } = [];
        public int Steps { get; set; }

        /// <summary>The same person has driven all of it.</summary>
        public bool IsWhole { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<int, Wheel> _wheels = [];
    private readonly bool[] _isAuto = [.. Enumerable.Repeat(true, HeatRules.Cars)];
    private Lap[] _laps = [];
    private LapBook _book = new(HeatRules.Cars);
    private Road.Run? _run;
    private DateTimeOffset _litAt;

    private TrackChoice _tracks = new(road);

    public Road Road => _tracks.Now;

    public Heat Heat { get; private set; } = HeatRules.New();

    public Watch? Watch { get; private set; }

    public Season Season { get; set; } = Season.Empty;

    /// <summary>The track of a room, whose laps are only for the friends there.</summary>
    public bool IsPrivate { get; init; }

    public DateTimeOffset StartedAt { get; private set; }

    public BestLap? Best { get; private set; }

    /// <summary>The commentator of this track.</summary>
    public Booth Booth { get; } = new();

    /// <summary>An AI is making the next track.</summary>
    public bool IsDesigning { get; set; }

    /// <summary>When the last race ended, on the clock of TimeAt.</summary>
    public double? EndedAt { get; set; }

    /// <summary>The step that the pages were told about last.</summary>
    public int Told { get; set; }

    /// <summary>What happens in a race while the server goes on by some steps.</summary>
    /// <param name="Laps">Each person's lap that is their best of this race so far.</param>
    /// <param name="BestLap">The one of them that beat the best lap on the track.</param>
    /// <param name="Track">The track these laps were driven on. The paddock may have another one by the time they are kept.</param>
    public sealed record Progress(IReadOnlyList<News> News, IReadOnlyList<BestLap> Laps, BestLap? BestLap, string Track, bool IsOver);

    /// <summary>Seconds since the start of the race. It goes on after the end.</summary>
    public double TimeAt(DateTimeOffset now) => (now - _litAt).TotalSeconds - (double)Road.Go / Road.Rate;

    public IReadOnlyList<CarNow> Cars => _run?.Cars ?? [];

    /// <summary>Somebody has taken the wheel, so there is a race to talk about.</summary>
    public bool IsAnybodyDriving
    {
        get
        {
            lock (_gate)
            {
                return _wheels.Values.Any(w => w.IsHeld);
            }
        }
    }

    public void Join(int client, string userId, string name, Driver driver) => Change(heat => HeatRules.Join(heat, client, userId, name, driver));

    public void Rename(string userId, string name)
    {
        lock (_gate)
        {
            Heat = HeatRules.Rename(Heat, userId, name);
            Season = Season.Rename(userId, name);
            Best = Best?.UserId == userId ? Best with { Name = HeatRules.CleanName(name, Best.Color) } : Best;
        }
    }

    /// <summary>Drops what is known about somebody. They may drive on, and the lap they are in doesn't count.</summary>
    public void Forget(string userId)
    {
        lock (_gate)
        {
            Rename(userId, "");
            Season = Season.Without(userId);
            Best = Best?.UserId == userId ? null : Best;
            Booth.Fresh = null;

            foreach (var seat in Heat.People.Where(s => s.UserId == userId && s.Number < _laps.Length))
            {
                _laps[seat.Number].IsWhole = false;
            }
        }
    }

    public void Leave(int client)
    {
        lock (_gate)
        {
            if (Heat.Of(client) is { } seat)
            {
                _wheels.Remove(seat.Number);
                Drive(seat.Number, isAuto: true);
            }

            Heat = HeatRules.Leave(Heat, client);
        }
    }

    public void Start(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (HeatRules.WhyNotStart(Heat) is { } reason)
            {
                throw new UserException(reason);
            }

            Heat = HeatRules.Start(Heat);
            _run = Road.Start(HeatRules.Laps, HeatRules.Cars);
            _litAt = now;
            StartedAt = now;
            _wheels.Clear();
            Array.Fill(_isAuto, true);
            _laps = [.. Enumerable.Range(0, HeatRules.Cars).Select(_ => new Lap())];
            _book = new LapBook(HeatRules.Cars);
            var season = Season;
            Watch = new Watch(Road, (user, turn) => season.CrashesToday(user, Road.Track.Id, turn, now.UtcDateTime), user => season.WinsToday(user, now.UtcDateTime), Best?.Time ?? 0);
            Booth.Reset();
        }
    }

    /// <summary>Ends the race without a result.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            Heat = Heat with { Phase = Phase.Open, Results = [] };
            _run = null;
        }
    }

    /// <param name="mayWait">The track waits for the end of a race that is on. Without this the track is not taken then.</param>
    /// <returns>Whether the track is open now.</returns>
    public bool Switch(Road next, bool mayWait = false)
    {
        lock (_gate)
        {
            var isRacing = Heat.Phase == Phase.Racing;
            _tracks = _tracks.Switch(next, isRacing, mayWait);

            if (isRacing)
            {
                return false;
            }

            Best = null;
            Stop();
            return true;
        }
    }

    /// <summary>Opens the track that waited for the end of the race. The results of that race stay on the screen.</summary>
    /// <returns>Whether there was one.</returns>
    public bool OpenNext()
    {
        lock (_gate)
        {
            var open = _tracks.OpenNext(Heat.Phase == Phase.Racing);

            if (ReferenceEquals(open, _tracks))
            {
                return false;
            }

            _tracks = open;
            Best = null;
            return true;
        }
    }

    public void SetBest(string trackId, BestLap? best)
    {
        lock (_gate)
        {
            if (Road.Track.Id == trackId && best != null && (Best == null || best.Time < Best.Time))
            {
                Best = best;
            }
        }
    }

    public void Hear(int client, RaceInput input)
    {
        lock (_gate)
        {
            if (Heat.Phase != Phase.Racing || input.Race != Heat.Race || _run == null || Heat.Of(client) is not { } seat)
            {
                return;
            }

            if (!_wheels.TryGetValue(seat.Number, out var wheel))
            {
                _wheels[seat.Number] = wheel = new Wheel();
            }

            wheel.Hear(input.Step, input.Inputs, _run.Tick);
        }
    }

    /// <summary>Drives on to the present.</summary>
    /// <returns>What happened, or null when there is no race.</returns>
    public Progress? Advance(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (Heat.Phase != Phase.Racing || _run is not { } run)
            {
                return null;
            }

            var due = (int)((now - _litAt).TotalSeconds * Road.Rate) - run.Tick;

            if (due > MostSteps)
            {
                _litAt += TimeSpan.FromSeconds((double)(due - MostSteps) / Road.Rate);
                due = MostSteps;
            }

            var news = new List<News>();
            var laps = new List<BestLap>();
            BestLap? best = null;

            for (; due > 0; due--)
            {
                foreach (var (seat, wheel) in _wheels)
                {
                    var hands = wheel.Take(run.Tick + 1);
                    Drive(seat, !wheel.IsHeld);

                    if (hands is { } held)
                    {
                        run.Hold(seat, held.Hand, held.Flags);
                    }
                }

                var events = run.Step();
                best = CountLaps(run, events, laps) ?? best;
                news.AddRange(Watch!.See(Heat, run.Cars, events, run.Time));
            }

            var isOver = HeatRules.IsOver(Heat, run.Cars, run.Time);

            if (isOver)
            {
                Heat = HeatRules.Finish(Heat, run.Cars, _book.Best);
            }

            return new Progress(news, laps, best, Road.Track.Id, isOver);
        }
    }

    /// <summary>Everything the browsers need to go on from here.</summary>
    public RaceState? State()
    {
        lock (_gate)
        {
            return _run is { } run
                ? new RaceState { Race = Heat.Race, Step = run.Tick, Cars = run.Save(), Early = [.. Enumerable.Range(0, HeatRules.Cars).Select(s => unchecked((byte)(_wheels.TryGetValue(s, out var w) ? w.Early : 0)))] }
                : null;
        }
    }

    private void Change(Func<Heat, Heat> change)
    {
        lock (_gate)
        {
            Heat = change(Heat);
        }
    }

    private void Drive(int seat, bool isAuto)
    {
        if (_isAuto[seat] == isAuto)
        {
            return;
        }

        _isAuto[seat] = isAuto;
        _run?.Sit(seat, isAuto);

        if (_laps.Length > 0)
        {
            _laps[seat].IsWhole = false;
        }
    }

    /// <param name="kept">Gets each person's lap that is worth keeping.</param>
    /// <returns>A lap that beat the best one on the track.</returns>
    private BestLap? CountLaps(Road.Run run, IReadOnlyList<Happening> events, List<BestLap> kept)
    {
        BestLap? best = null;

        for (var seat = 0; seat < _laps.Length; seat++)
        {
            var lap = _laps[seat];

            if (!lap.IsWhole)
            {
                continue;
            }

            if (lap.Steps % Marks.StepsPerMark == 0)
            {
                Marks.Add(lap.Path, run.Cars[seat]);
            }

            lap.Steps++;
        }

        foreach (var e in events.Where(e => e.Type == "lap"))
        {
            var (lap, person) = (_laps[e.Seat], Heat.Seats[e.Seat]);
            var worth = _book.Count(e.Seat, e.Power, isOwn: lap.IsWhole && person.IsPerson, Best?.Time);

            if (worth != LapWorth.Nothing)
            {
                var driven = new BestLap(person.UserId, person.Name, person.Number, Math.Round(e.Power, 3), [.. lap.Path], IsForEverybody: !IsPrivate);
                kept.Add(driven);

                if (worth == LapWorth.TrackBest)
                {
                    Best = best = driven;
                }
            }

            _laps[e.Seat] = new Lap { IsWhole = !_isAuto[e.Seat] };
        }

        return best;
    }
}
