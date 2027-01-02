/// <summary>What the commentator can talk about. The names are also the keys of the ready phrases in private/phrases.</summary>
public enum Moment
{
    Start,
    Lead,
    Pass,
    Slingshot,
    Touch,
    Feud,
    Crash,
    CrashAgain,
    Takeover,
    LastLap,
    LastLapClose,
    Record,
    Win,
    WinAgain,
    Photo,
    Finish,

    /// <summary>Nothing happens, and one car hunts another.</summary>
    Chase,

    /// <summary>Nothing happens, and somebody is far ahead.</summary>
    Alone,
}

/// <summary>Something worth a word, with everything the word may say. All of it comes from the race.</summary>
/// <param name="A">The one it is about.</param>
/// <param name="B">The other one, or nothing.</param>
/// <param name="Weight">What is heavier is said first.</param>
/// <param name="At">Seconds since the start.</param>
/// <param name="Until">After this it is old news.</param>
/// <param name="Count">How many times it has happened today, or how many laps or wins.</param>
public sealed record News(Moment Moment, string A, string B, int Weight, double At, double Until, int Turn = 0, int Count = 0, double Gap = 0);

/// <summary>Looks at a race step by step and finds what is worth a word.</summary>
/// <param name="crashesBefore">How many times somebody has crashed in a corner of this track today, before this race: the user's id and the number of the corner.</param>
/// <param name="winsBefore">How many races somebody has won today.</param>
/// <param name="record">The best lap on the track, or 0.</param>
public sealed class Watch(Road road, Func<string, int, int> crashesBefore, Func<string, int> winsBefore, double record)
{
    // A pass counts when the cars have stayed in the new order for this long
    private const double PassSettles = 0.3;
    private const double PhotoGap = 0.2;

    private readonly Dictionary<(int, int), double> _passing = [];
    private readonly Dictionary<(int, int), int> _swaps = [];
    private readonly Dictionary<(int, int), double> _touched = [];
    private readonly Dictionary<(int, int), int> _crashes = [];
    private readonly List<int> _finished = [];
    private double _record = record;
    // The win, held back for a blink, because a photo finish is the better story
    private News? _win;
    private bool _isStartTold;
    private bool _isLastLapTold;
    private int[] _order = [];

    /// <summary>Crashes in this race: the seat and the number of the corner.</summary>
    public IReadOnlyDictionary<(int Seat, int Turn), int> Crashes => _crashes;

    /// <summary>The seats from the first to the last, once a change has settled.</summary>
    public IReadOnlyList<int> Order => _order;

    /// <summary>How often two cars have changed places.</summary>
    public int Swaps(int a, int b) => _swaps.GetValueOrDefault(Pair(a, b));

    public IReadOnlyList<News> See(Heat heat, IReadOnlyList<CarNow> cars, IReadOnlyList<Happening> events, double time)
    {
        var news = new List<News>();

        if (_order.Length == 0)
        {
            _order = [.. HeatRules.Order(cars)];
        }

        if (time < 0)
        {
            return news;
        }

        if (!_isStartTold)
        {
            _isStartTold = true;
            news.Add(new News(Moment.Start, heat.Seats[_order[0]].Name, "", 90, time, time + 2.5));
        }

        foreach (var e in events)
        {
            Hear(heat, cars, e, time, news);
        }

        if (_win is { } win && time - win.At >= PhotoGap)
        {
            _win = null;
            news.Add(win);
        }

        FindPasses(heat, cars, time, news);
        FindLastLap(heat, cars, time, news);
        return news;
    }

    /// <summary>What there is to say when nothing happens.</summary>
    public News? Quiet(Heat heat, IReadOnlyList<CarNow> cars, double time)
    {
        var order = _order.Where(s => cars[s].Done <= 0).ToList();
        // The closest fight with a person in it, or behind the leader
        var fights = order.Zip(order.Skip(1), (ahead, behind) => (Ahead: ahead, Behind: behind, Gap: GapOf(cars, ahead, behind)))
            .Where(f => heat.Seats[f.Ahead].IsPerson || heat.Seats[f.Behind].IsPerson || f.Ahead == order[0]).OrderBy(f => f.Gap).ToList();

        if (fights.Count == 0)
        {
            return null;
        }

        if (fights[0].Gap < 1.2)
        {
            return new News(Moment.Chase, heat.Seats[fights[0].Behind].Name, heat.Seats[fights[0].Ahead].Name, 10, time, time + 1.5, Gap: fights[0].Gap);
        }

        var lead = GapOf(cars, order[0], order[1]);
        return lead > 1.5 ? new News(Moment.Alone, heat.Seats[order[0]].Name, heat.Seats[order[1]].Name, 8, time, time + 1.5, Gap: lead) : null;
    }

    /// <summary>Seconds between two cars.</summary>
    public double GapOf(IReadOnlyList<CarNow> cars, int ahead, int behind) => Math.Max(0, (cars[ahead].Progress - cars[behind].Progress) * road.Length / Math.Max(20, cars[behind].Speed));

    private void Hear(Heat heat, IReadOnlyList<CarNow> cars, Happening e, double time, List<News> news)
    {
        var seat = heat.Seats[e.Seat];
        var extra = seat.IsPerson ? 25 : 0;

        switch (e.Type)
        {
            case "crash":
            {
                var turn = road.TurnAt(cars[e.Seat].Progress)?.Number ?? 0;
                _crashes[(e.Seat, turn)] = _crashes.GetValueOrDefault((e.Seat, turn)) + 1;
                var times = _crashes[(e.Seat, turn)] + (seat.IsPerson ? crashesBefore(seat.UserId, turn) : 0);
                news.Add(new News(seat.IsPerson && times > 1 && turn > 0 ? Moment.CrashAgain : Moment.Crash, seat.Name, "", 60 + extra, time, time + 2.5, turn, times));
                break;
            }

            case "touch" when e.Power > 5:
            {
                var pair = Pair(e.Seat, e.Other);
                var other = heat.Seats[e.Other];

                if ((seat.IsPerson || other.IsPerson) && time - _touched.GetValueOrDefault(pair, -99) > 6)
                {
                    _touched[pair] = time;
                    news.Add(new News(Moment.Touch, seat.Name, other.Name, seat.IsPerson && other.IsPerson ? 55 : 32, time, time + 1.8));
                }

                break;
            }

            case "lap" when seat.IsPerson && _record > 0 && e.Power < _record:
                _record = e.Power;
                news.Add(new News(Moment.Record, seat.Name, "", 72, time, time + 4, Gap: e.Power));
                break;

            case "finish":
                HearFinish(heat, cars, e, time, news);
                break;
        }
    }

    private void HearFinish(Heat heat, IReadOnlyList<CarNow> cars, Happening e, double time, List<News> news)
    {
        var seat = heat.Seats[e.Seat];
        _finished.Add(e.Seat);

        if (_finished.Count == 1)
        {
            var wins = seat.IsPerson ? winsBefore(seat.UserId) + 1 : 1;
            _win = new News(wins > 1 ? Moment.WinAgain : Moment.Win, seat.Name, "", 100, time, time + 4, Count: wins);
            return;
        }

        var before = _finished[^2];
        var gap = e.Power - cars[before].Done;

        if (gap >= 0 && gap < PhotoGap && (seat.IsPerson || heat.Seats[before].IsPerson))
        {
            _win = _finished.Count == 2 ? null : _win;
            news.Add(new News(Moment.Photo, heat.Seats[before].Name, seat.Name, _finished.Count == 2 ? 100 : 80, time, time + 3.5, Gap: gap, Count: _finished.Count - 1));
        }
        else if (seat.IsPerson)
        {
            news.Add(new News(Moment.Finish, seat.Name, "", 65, time, time + 4, Count: _finished.Count));
        }
    }

    private void FindPasses(Heat heat, IReadOnlyList<CarNow> cars, double time, List<News> news)
    {
        var now = HeatRules.Order(cars).ToArray();

        // Two cars that change places over and over are neighbours each time, so it is enough to look at neighbours
        for (var i = _order.Length - 1; i > 0; i--)
        {
            var (ahead, behind) = (_order[i - 1], _order[i]);

            if (Array.IndexOf(now, ahead) < Array.IndexOf(now, behind))
            {
                _passing.Remove((behind, ahead));
            }
            else if (!_passing.TryAdd((behind, ahead), time) && time - _passing[(behind, ahead)] >= PassSettles)
            {
                _passing.Remove((behind, ahead));
                (_order[i - 1], _order[i]) = (behind, ahead);
                Pass(heat, cars, behind, ahead, i, time, news);
            }
        }
    }

    private void Pass(Heat heat, IReadOnlyList<CarNow> cars, int ahead, int behind, int place, double time, List<News> news)
    {
        var (a, b) = (heat.Seats[ahead], heat.Seats[behind]);
        var pair = Pair(ahead, behind);
        var swaps = _swaps[pair] = _swaps.GetValueOrDefault(pair) + 1;

        // The first seconds are a crowd, and who has finished is no longer racing
        if (time < 2.5 || cars[ahead].Done > 0 || cars[behind].Done > 0)
        {
            return;
        }

        var people = (a.IsPerson ? 1 : 0) + (b.IsPerson ? 1 : 0);

        if (people > 0 && swaps >= 3 && swaps % 2 == 1)
        {
            news.Add(new News(Moment.Feud, a.Name, b.Name, 58 + 10 * people, time, time + 2.5, Count: swaps));
        }
        else if (place == 1)
        {
            news.Add(new News(Moment.Lead, a.Name, b.Name, 62 + 10 * people, time, time + 2.2, Count: place));
        }
        else if (people > 0)
        {
            // The tow fades slowly, so this one has just come out of it
            var isSlingshot = cars[ahead].Draft > 0.3;
            news.Add(new News(isSlingshot ? Moment.Slingshot : Moment.Pass, a.Name, b.Name, 34 + 10 * people + (a.IsPerson ? 6 : 0), time, time + 1.8, Count: place));
        }
    }

    private void FindLastLap(Heat heat, IReadOnlyList<CarNow> cars, double time, List<News> news)
    {
        if (_isLastLapTold || _order.Length < 2 || cars[_order[0]].Progress < HeatRules.Laps - 1)
        {
            return;
        }

        _isLastLapTold = true;
        var gap = GapOf(cars, _order[0], _order[1]);
        news.Add(new News(gap < 0.9 ? Moment.LastLapClose : Moment.LastLap, heat.Seats[_order[0]].Name, heat.Seats[_order[1]].Name, 78, time, time + 3.5, Gap: gap));
    }

    private static (int, int) Pair(int a, int b) => a < b ? (a, b) : (b, a);
}
