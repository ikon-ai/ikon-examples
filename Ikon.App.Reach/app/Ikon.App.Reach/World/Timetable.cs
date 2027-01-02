/// <summary>Trips that call at the same stops and never overtake each other, in the order they leave.</summary>
/// <param name="Pattern">The city's pattern, or -1 when the trips are not in the real timetable.</param>
/// <param name="Trips">Arrival and departure at each stop in turn, in seconds after midnight.</param>
public sealed record Lane(int Pattern, string Mode, int[] Stops, IReadOnlyList<int[]> Trips);

/// <summary>Trips that are not in the real timetable, for the page to draw.</summary>
/// <param name="Shape">The city's shape they run along, or -1 for straight lines between the stops.</param>
/// <param name="Dist">Metres along the shape at each stop. Empty without a shape.</param>
/// <param name="Times">Arrival and departure at each stop in seconds after the start.</param>
public sealed record Extra(string Mode, string Name, int[] Stops, int Shape, double[] Dist, int[] Times, int[] Starts);

/// <summary>A day of the city with a person's changes made to it, and how far you get in it.</summary>
public sealed class Timetable
{
    public const double WalkSpeed = 1.3;

    /// <summary>A walk along streets is this much longer than the straight line.</summary>
    public const double Detour = 1.25;

    /// <summary>Straight metres walked in a second.</summary>
    public const double MetresPerSecond = WalkSpeed / Detour;

    /// <summary>The longest walk after a ride, in straight metres.</summary>
    public const double LongestWalk = 1200;

    public const int Never = int.MaxValue;

    private const double TransferWalk = 400;
    private const int TransferSeconds = 60;
    private const int MostRides = 5;
    private const int FirstTrip = 5 * 3600 + 1800;
    private const int LastTrip = 24 * 3600;

    private readonly City _city;
    private readonly List<Lane> _lanes = [];
    private readonly List<(int Lane, int Position)>[] _calls;
    private readonly (int Stop, int Seconds)[]?[] _walks;
    private readonly int[] _platform;

    /// <summary>The city's patterns whose real trips don't run, because a change closed or replaced them.</summary>
    public IReadOnlyList<int> Gone { get; }
    public IReadOnlyList<Extra> Extras { get; }

    public Timetable(City city, IReadOnlyList<Change> changes)
    {
        _city = city;
        _walks = new (int, int)[]?[city.Stops.Count];
        _calls = new List<(int, int)>[city.Stops.Count];
        _platform = [.. city.ModesAt.Select(m => m.Contains("metro") ? 90 : m.Contains("train") ? 60 : 0)];

        var closed = changes.Where(c => c.Kind == ChangeKind.Close).SelectMany(c => c.Lines).ToHashSet();
        var skipped = changes.Where(c => c.Kind == ChangeKind.Skip).SelectMany(c => c.Stops).ToHashSet();
        var every = new Dictionary<int, int>();

        // When several changes set how often a line runs, the last one is used
        foreach (var change in changes.Where(c => c.Kind == ChangeKind.Every))
        {
            foreach (var line in change.Lines)
            {
                every[line] = change.Minutes;
            }
        }

        var extras = new List<Extra>();
        var gone = new List<int>();

        foreach (var direction in Enumerable.Range(0, city.Patterns.Count).GroupBy(p => (city.Patterns[p].Route, city.Patterns[p].Dir)))
        {
            var line = direction.Key.Route;

            if (closed.Contains(line))
            {
                gone.AddRange(direction);
            }
            else if (every.TryGetValue(line, out var minutes))
            {
                gone.AddRange(direction);
                extras.Add(Evenly(direction, minutes));
            }
            else
            {
                foreach (var pattern in direction)
                {
                    AddLanes(pattern, city.Lines[line].Mode, city.Patterns[pattern].Stops, city.Trips[pattern], skipped);
                }
            }
        }

        foreach (var change in changes.Where(c => c.Kind == ChangeKind.NewLine))
        {
            extras.Add(Straight(change, change.Stops));
            extras.Add(Straight(change, [.. change.Stops.Reverse()]));
        }

        foreach (var extra in extras)
        {
            AddLanes(-1, extra.Mode, extra.Stops, [.. extra.Starts.Select(s => extra.Times.Select(t => t + s).ToArray())], skipped);
        }

        Gone = gone;
        Extras = extras;

        for (var lane = 0; lane < _lanes.Count; lane++)
        {
            for (var i = 0; i < _lanes[lane].Stops.Length; i++)
            {
                (_calls[_lanes[lane].Stops[i]] ??= []).Add((lane, i));
            }
        }
    }

    /// <summary>Seconds after the start at which you reach each stop, or <see cref="Never"/> past the limit.</summary>
    /// <remarks>
    /// The rounds of RAPTOR (Delling, Pajor and Werneck, "Round-Based Public Transit Routing", 2012): round k rides one
    /// more vehicle from every stop that round k-1 reached sooner than before.
    /// </remarks>
    public int[] From(double x, double y, int start, int limit)
    {
        var count = _city.Stops.Count;
        var end = start + limit;
        var best = new int[count];
        var before = new int[count];
        Array.Fill(best, Never);
        var reached = new List<int>();

        foreach (var (stop, metres) in _city.StopsWithin(x, y, limit * MetresPerSecond))
        {
            best[stop] = start + (int)(metres / MetresPerSecond) + _platform[stop];

            if (best[stop] <= end)
            {
                reached.Add(stop);
            }
            else
            {
                best[stop] = Never;
            }
        }

        var boardAt = new Dictionary<int, int>();

        for (var round = 1; round <= MostRides && reached.Count > 0; round++)
        {
            boardAt.Clear();

            foreach (var stop in reached)
            {
                foreach (var (lane, position) in _calls[stop] ?? [])
                {
                    if (!boardAt.TryGetValue(lane, out var first) || position < first)
                    {
                        boardAt[lane] = position;
                    }
                }
            }

            Array.Copy(best, before, count);
            var rode = new HashSet<int>();

            foreach (var (index, first) in boardAt)
            {
                var lane = _lanes[index];
                var trip = -1;

                for (var i = first; i < lane.Stops.Length; i++)
                {
                    var stop = lane.Stops[i];

                    if (trip >= 0 && lane.Trips[trip][2 * i] is var arrives && arrives < best[stop] && arrives <= end)
                    {
                        best[stop] = arrives;
                        rode.Add(stop);
                    }

                    if (before[stop] == Never)
                    {
                        continue;
                    }

                    // The first round starts on the platform. Later ones need time to change
                    var ready = before[stop] + (round > 1 ? TransferSeconds : 0);

                    if (trip < 0 || lane.Trips[trip][2 * i + 1] > ready)
                    {
                        var earlier = FirstLeaving(lane, i, ready, trip < 0 ? lane.Trips.Count : trip);
                        trip = earlier >= 0 ? earlier : trip;
                    }
                }
            }

            var walked = new HashSet<int>(rode);

            foreach (var stop in rode)
            {
                var at = best[stop];

                foreach (var (to, seconds) in Walks(stop))
                {
                    if (at + seconds < best[to] && at + seconds <= end)
                    {
                        best[to] = at + seconds;
                        walked.Add(to);
                    }
                }
            }

            reached = [.. walked];
        }

        for (var i = 0; i < count; i++)
        {
            best[i] = best[i] == Never ? Never : best[i] - start;
        }

        return best;
    }

    /// <summary>How many people live and work where you get within the limit.</summary>
    public (int Residents, int Jobs) People(double x, double y, int[] reached, int limit)
    {
        var there = new HashSet<Square>(ReferenceEqualityComparer.Instance);

        foreach (var (square, _) in _city.SquaresWithin(x, y, limit * MetresPerSecond))
        {
            there.Add(square);
        }

        for (var i = 0; i < reached.Length; i++)
        {
            if (reached[i] != Never)
            {
                foreach (var (square, _) in _city.SquaresWithin(_city.Stops[i].X, _city.Stops[i].Y, Math.Min((limit - reached[i]) * MetresPerSecond, LongestWalk)))
                {
                    there.Add(square);
                }
            }
        }

        return (there.Sum(s => s.Residents), there.Sum(s => s.Jobs));
    }

    // The first trip that leaves this stop when you are ready, among those before a trip
    private static int FirstLeaving(Lane lane, int position, int ready, int before)
    {
        var (low, high, found) = (0, before - 1, -1);

        while (low <= high)
        {
            var middle = (low + high) / 2;

            if (lane.Trips[middle][2 * position + 1] >= ready)
            {
                found = middle;
                high = middle - 1;
            }
            else
            {
                low = middle + 1;
            }
        }

        return found;
    }

    private (int Stop, int Seconds)[] Walks(int stop) => _walks[stop] ??=
    [
        .. _city.StopsWithin(_city.Stops[stop].X, _city.Stops[stop].Y, TransferWalk)
            .Where(s => s.Stop != stop)
            .Select(s => (s.Stop, (int)(s.Metres / MetresPerSecond) + _platform[stop] + _platform[s.Stop])),
    ];

    private void AddLanes(int pattern, string mode, int[] stops, IReadOnlyList<int[]> trips, HashSet<int> skipped)
    {
        if (stops.Any(skipped.Contains))
        {
            var kept = Enumerable.Range(0, stops.Length).Where(i => !skipped.Contains(stops[i])).ToArray();
            stops = [.. kept.Select(i => stops[i])];
            trips = [.. trips.Select(t => kept.SelectMany(i => new[] { t[2 * i], t[2 * i + 1] }).ToArray())];
        }

        if (stops.Length < 2)
        {
            return;
        }

        var lanes = new List<List<int[]>>();

        foreach (var trip in trips)
        {
            var lane = lanes.FirstOrDefault(l => NeverOvertakes(l[^1], trip));

            if (lane == null)
            {
                lanes.Add([trip]);
            }
            else
            {
                lane.Add(trip);
            }
        }

        _lanes.AddRange(lanes.Select(l => new Lane(pattern, mode, stops, l)));
    }

    private static bool NeverOvertakes(int[] earlier, int[] later)
    {
        for (var i = 0; i < earlier.Length; i++)
        {
            if (later[i] < earlier[i])
            {
                return false;
            }
        }

        return true;
    }

    // The direction's usual route, with the ride times of its trip closest to noon, all day long
    private Extra Evenly(IEnumerable<int> direction, int minutes)
    {
        var patterns = direction.ToList();
        var usual = patterns.MaxBy(p => _city.Trips[p].Count);
        var trips = _city.Trips[usual];
        var typical = trips.MinBy(t => Math.Abs(t[1] - 12 * 3600))!;
        var from = patterns.Where(p => _city.Trips[p].Count > 0).Min(p => _city.Trips[p][0][1]);
        var to = patterns.Where(p => _city.Trips[p].Count > 0).Max(p => _city.Trips[p][^1][1]);
        var pattern = _city.Patterns[usual];
        var line = _city.Lines[pattern.Route];
        return new Extra(line.Mode, line.Short, pattern.Stops, pattern.Shape, pattern.Dist, [.. typical.Select(t => t - typical[1])], Starts(from, to, minutes));
    }

    private Extra Straight(Change change, int[] stops)
    {
        var (speed, wait) = Changes.Vehicles[change.Mode];
        var times = new int[stops.Length * 2];

        for (var i = 1; i < stops.Length; i++)
        {
            var (a, b) = (_city.Stops[stops[i - 1]], _city.Stops[stops[i]]);
            times[2 * i] = times[2 * i - 1] + (int)(City.Distance(a.X, a.Y, b.X, b.Y) * 1.1 / speed);
            times[2 * i + 1] = times[2 * i] + wait;
        }

        return new Extra(change.Mode, change.Name, stops, -1, [], times, Starts(FirstTrip, LastTrip, change.Minutes));
    }

    private static int[] Starts(int from, int to, int minutes) => [.. Enumerable.Range(0, (to - from) / (minutes * 60) + 1).Select(i => from + i * minutes * 60)];
}
