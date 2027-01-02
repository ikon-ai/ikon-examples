public sealed record Span(double From, double To, Girder Girder);

/// <param name="Bad">It stands where no pier may, because no span reaches over the place.</param>
public sealed record Pier(double Ch, double X, double Y, double Ground, double Top, double Pile, bool InWater, bool Tower, bool Bad);

public sealed record Station(string Name, double Ch, double X, double Y, double Z, double Heading);

public sealed record CostLine(string Item, double Millions);

/// <summary>Why a line cannot be built as it is.</summary>
public sealed record Problem(string Text, Spot? At = null);

/// <summary>
/// The whole viaduct for one line. The plan says only where the line goes, and everything else follows from it here:
/// spans and piers by the cheapest arrangement that keeps off streets, buildings and protected ground, the height of
/// the rails by what has to pass underneath, and stations where they reach the most homes. It takes a few tens of
/// milliseconds, so it runs while a bend is dragged.
/// </summary>
public sealed class Viaduct
{
    private const double Step = 5;
    private const double LongestSpan = 220;
    private const double Forbidden = 60;
    // Homes a further station must reach to be worth building
    private const int HomesPerStation = 500;
    private const double GradeSmoothing = 80;

    private readonly Site _site;
    private readonly Plan _plan;
    private readonly TrackPoint[] _at;
    private readonly bool[] _water;
    private readonly SiteArea?[] _protected;
    private readonly List<Problem> _problems = [];
    private double _fromStop;
    private double _inBuildings;

    public Track Track { get; }
    public Plan Plan => _plan;
    public IReadOnlyList<Span> Spans { get; }
    public IReadOnlyList<Pier> Piers { get; }
    public IReadOnlyList<Station> Stations { get; }
    public IReadOnlyList<CostLine> Costs { get; }
    public IReadOnlyList<Problem> Problems => _problems;
    /// <summary>Buildings in the way, as places in the site's list.</summary>
    public IReadOnlyList<int> InTheWay { get; private set; } = [];
    public IReadOnlyList<double> Rails { get; }
    public int Homes { get; }
    public double Budget { get; }
    public double Cost => Costs.Sum(c => c.Millions);
    /// <summary>How far the line is from being buildable, and then how expensive it is: lower is better.</summary>
    public double Score => InTheWay.Count * 6 + _inBuildings / 4 + Piers.Count(p => p.Bad) * 15 + Problems.Count * 10 + Math.Max(0, Rules.HomesWanted - Homes) / 60.0
        + Track.Radii.Sum(r => Math.Max(0, Rules.TightestCurve - r)) / 5 + Math.Max(0, Cost - Budget) + Cost / 5 + _fromStop / 20;

    public double Minutes => Track.Length / 14 / 60 + Math.Max(Stations.Count - 2, 0) * 0.6;

    public Viaduct(Site site, Plan plan)
    {
        _site = site;
        _plan = plan;
        Track = new Track(plan.Points);
        var count = Math.Max((int)Math.Round(Track.Length / Step), 2);
        _at = [.. Enumerable.Range(0, count + 1).Select(i => Track.At(Track.Length * i / count))];
        _water = [.. _at.Select(p => site.InWater(p.X, p.Y) || (Has(WhatIf.Sea) && site.GroundZ(p.X, p.Y) < Rules.SeaRise))];
        _protected = [.. _at.Select(p => site.ProtectedAt(p.X, p.Y))];
        Budget = Rules.Budget * (Has(WhatIf.Budget) ? Rules.LessMoney : 1);

        var (spans, bad) = PlacePiers();
        Spans = spans;
        var stops = PlaceStations();
        Rails = RailHeights(stops);
        Piers = [.. bad.Select(b => MakePier(b.Index, b.Bad))];
        Stations = NameStations(stops);
        Homes = site.HomesNear([.. Stations.Select(s => (s.X, s.Y))], Rules.Walk);
        Costs = Price();
        FindProblems();
    }

    private bool Has(string whatIf) => _plan.WhatIfs.Contains(whatIf);

    private double WaterClearance => Rules.OverWater + (Has(WhatIf.Sea) ? Rules.SeaRise : 0);

    private int IndexAt(double ch) => Math.Clamp((int)Math.Round(ch / Track.Length * (_at.Length - 1)), 0, _at.Length - 1);

    /// <summary>The cheapest row of spans from one end to the other: for each point, the best way to have reached it.</summary>
    private (List<Span> Spans, List<(int Index, bool Bad)> Piers) PlacePiers()
    {
        var n = _at.Length;
        var banned = new bool[n];
        var pier = new double[n];
        var best = new double[n];
        var from = new int[n];
        var girders = new Girder[n];

        for (var i = 1; i < n - 1; i++)
        {
            banned[i] = !MayStandAt(i);
            pier[i] = Rules.PierCost + (_site.BedrockDepth(_at[i].X, _at[i].Y) + 2) * Rules.PileCostPerMetre
                + (_water[i] ? Rules.WaterPierExtra : 0) + (banned[i] ? Forbidden : 0);
        }

        for (var i = 1; i < n; i++)
        {
            best[i] = double.MaxValue;

            for (var j = i - 1; j >= 0 && _at[i].Ch - _at[j].Ch <= LongestSpan; j--)
            {
                if (best[j] == double.MaxValue)
                {
                    continue;
                }

                var length = _at[i].Ch - _at[j].Ch;

                foreach (var girder in Rules.Girders)
                {
                    var cost = best[j] + pier[i] + length * girder.CostPerMetre + girder.FixedCost;

                    if (length >= girder.Shortest && length <= girder.Longest && cost < best[i])
                    {
                        (best[i], from[i], girders[i]) = (cost, j, girder);
                    }
                }
            }
        }

        var spans = new List<Span>();
        var piers = new List<(int, bool)>();

        for (var i = n - 1; i > 0; i = from[i])
        {
            spans.Insert(0, new Span(_at[from[i]].Ch, _at[i].Ch, girders[i]));

            if (from[i] > 0)
            {
                piers.Insert(0, (from[i], banned[from[i]]));
            }
        }

        return (spans, piers);
    }

    private bool MayStandAt(int i)
    {
        var p = _at[i];

        return _protected[i] == null
            && !_site.BuildingsNear(p.X, p.Y, Rules.FoundationHalf * 1.42).Any()
            && !_site.WaysNear(p.X, p.Y, 20).Any(w => w.Key.NeedsItsWidth && w.Value < w.Key.HalfWidth + Rules.FoundationHalf);
    }

    /// <summary>Stations at both ends, and between them those that together reach the most homes.</summary>
    private List<int> PlaceStations()
    {
        const int Stride = 4;
        var half = Rules.PlatformLength / 2;
        var first = IndexAt(half);
        var last = IndexAt(Track.Length - half);
        var options = new List<(int Index, double Worth)> { (first, 0) };

        foreach (var (from, to) in Track.Straights)
        {
            for (var i = IndexAt(from + half); i <= IndexAt(to - half) && to - from >= Rules.PlatformLength; i += Stride)
            {
                var p = _at[i];

                if (p.Ch - half < Rules.StationsApart || Track.Length - half - p.Ch < Rules.StationsApart || !_site.WaysNear(p.X, p.Y, Rules.StreetByStation).Any(w => !w.Key.Rail && w.Key.Cls != "cycleway"))
                {
                    continue;
                }

                var wanted = Has(WhatIf.Stop) && new Spot(p.X, p.Y).To(Rules.WantedStop) <= Rules.WantedStopReach;
                var worth = _site.HomesNear([(p.X, p.Y)], Rules.Walk) - HomesPerStation + (wanted ? 100_000 : 0);

                if (worth > 0)
                {
                    options.Add((i, worth));
                }
            }
        }

        var best = new double[options.Count];
        var before = new int[options.Count];

        for (var i = 1; i < options.Count; i++)
        {
            for (var j = 0; j < i; j++)
            {
                if (_at[options[i].Index].Ch - _at[options[j].Index].Ch >= Rules.StationsApart && best[j] + options[i].Worth > best[i])
                {
                    (best[i], before[i]) = (best[j] + options[i].Worth, j);
                }
            }
        }

        var chosen = new List<int> { last };

        for (var i = Array.IndexOf(best, best.Max()); i > 0; i = before[i])
        {
            chosen.Insert(0, options[i].Index);
        }

        chosen.Insert(0, first);
        return chosen;
    }

    /// <summary>
    /// The lowest rails that clear everything underneath, never steeper than allowed and level at the platforms. Averaging
    /// at the end rounds off each change of grade, and the heights are first widened by as much, so nothing dips too low.
    /// </summary>
    private double[] RailHeights(List<int> stops)
    {
        var n = _at.Length;
        var step = Track.Length / (n - 1);
        var reach = (int)Math.Ceiling(GradeSmoothing / step);
        var platform = (int)Math.Ceiling(Rules.PlatformLength / 2 / step) + reach;
        var need = new double[n];
        var span = 0;

        for (var i = 0; i < n; i++)
        {
            while (span + 1 < Spans.Count && Spans[span].To < _at[i].Ch)
            {
                span++;
            }

            var depth = Spans[span].Girder.Depth(Spans[span].To - Spans[span].From);
            need[i] = LowestUnderside(i) + depth + Rules.RailOverGirder;
        }

        var rails = new double[n];

        for (var i = 0; i < n; i++)
        {
            for (var j = Math.Max(i - reach, 0); j <= Math.Min(i + reach, n - 1); j++)
            {
                rails[i] = Math.Max(rails[i], need[j]);
            }
        }

        for (var changed = true; changed;)
        {
            changed = false;

            for (var i = 1; i < n; i++)
            {
                rails[i] = Math.Max(rails[i], rails[i - 1] - Rules.SteepestGrade * step);
            }

            for (var i = n - 2; i >= 0; i--)
            {
                rails[i] = Math.Max(rails[i], rails[i + 1] - Rules.SteepestGrade * step);
            }

            foreach (var stop in stops)
            {
                var (from, to) = (Math.Max(stop - platform, 0), Math.Min(stop + platform, n - 1));
                var level = rails[from..(to + 1)].Max();

                for (var i = from; i <= to; i++)
                {
                    changed |= level - rails[i] > 0.01;
                    rails[i] = level;
                }
            }
        }

        return [.. Enumerable.Range(0, n).Select(i => rails[Math.Max(i - reach, 0)..(Math.Min(i + reach, n - 1) + 1)].Average())];
    }

    private double LowestUnderside(int i)
    {
        var p = _at[i];
        var ground = Math.Max(_site.GroundZ(p.X, p.Y), 0);
        var lowest = ground + (_water[i] ? WaterClearance : Rules.OverLand);

        foreach (var (way, distance) in _site.WaysNear(p.X, p.Y, 20))
        {
            if (distance <= way.HalfWidth + Rules.DeckHalfWidth)
            {
                // A street or track on a bridge runs about 6 m above the ground there
                lowest = Math.Max(lowest, ground + way.Clear + (way.Bridge ? 6 : 0));
            }
        }

        foreach (var building in _site.BuildingsNear(p.X, p.Y, Rules.DeckHalfWidth + Rules.BesideBuildings))
        {
            if (building.LowEnoughToPassOver)
            {
                lowest = Math.Max(lowest, building.Top + 1);
            }
        }

        return lowest;
    }

    private Pier MakePier(int i, bool bad)
    {
        var p = _at[i];
        var sides = Spans.Where(s => Math.Abs(s.From - p.Ch) < 0.01 || Math.Abs(s.To - p.Ch) < 0.01).ToList();
        var depth = sides.Min(s => s.Girder.Depth(s.To - s.From));
        return new Pier(p.Ch, p.X, p.Y, _site.GroundZ(p.X, p.Y), Rails[i] - Rules.RailOverGirder - depth, _site.BedrockDepth(p.X, p.Y) + 2, _water[i],
            sides.Any(s => s.Girder.Name == "cable"), bad);
    }

    private List<Station> NameStations(List<int> stops)
    {
        var stations = new List<Station>();

        foreach (var i in stops)
        {
            var p = _at[i];
            var name = i == stops[0] ? "Kalasatama" : i == stops[^1] ? "Viikin tiedepuisto" : _site.PlaceNear(p.X, p.Y);

            if (stations.Any(s => s.Name == name) || (i != stops[^1] && name == "Viikin tiedepuisto"))
            {
                name = _site.WaysNear(p.X, p.Y, 200).Where(w => w.Key.Name != null).OrderBy(w => w.Value).Select(w => w.Key.Name).FirstOrDefault(n => stations.All(s => s.Name != n)) ?? name;
            }

            stations.Add(new Station(name, p.Ch, p.X, p.Y, Rails[i], p.Heading));
        }

        return stations;
    }

    private List<CostLine> Price()
    {
        var step = Track.Length / (_at.Length - 1);
        var barrier = _at.Count(p => _site.BuildingsNear(p.X, p.Y, Rules.NoiseDistance).Any(b => b.Residential)) * step;
        var costs = new List<CostLine>
        {
            new("Bridge deck", Spans.Sum(s => (s.To - s.From) * s.Girder.CostPerMetre + s.Girder.FixedCost)),
            new("Piers", Piers.Sum(p => Rules.PierCost + (p.InWater ? Rules.WaterPierExtra : 0))),
            new("Piles to the rock", Piers.Sum(p => p.Pile * Rules.PileCostPerMetre)),
            new("Stations", Stations.Count * Rules.StationCost),
            new("Noise barriers", barrier * Rules.NoiseBarrierCost),
        };
        costs.Add(new CostLine("Set aside for surprises", costs.Sum(c => c.Millions) * Rules.Contingency));
        return costs;
    }

    private void FindProblems()
    {
        for (var i = 0; i < Track.Radii.Count; i++)
        {
            if (Track.Radii[i] < Rules.TightestCurve)
            {
                _problems.Add(new Problem($"A curve is too tight: {Track.Radii[i]:0} m, and trains need {Rules.TightestCurve:0} m", _plan.Bends[i]));
            }
        }

        FindBuildings();

        foreach (var place in Piers.Where(p => p.Bad).GroupBy(p => Where(_site.ProtectedAt(p.X, p.Y))))
        {
            var piers = place.ToList();
            var middle = piers[piers.Count / 2];
            _problems.Add(new Problem($"{(piers.Count == 1 ? "A pier stands" : $"{piers.Count} piers stand")} {place.Key}", new Spot(middle.X, middle.Y)));
        }

        if (Has(WhatIf.Stop) && Stations.All(s => new Spot(s.X, s.Y).To(Rules.WantedStop) > Rules.WantedStopReach))
        {
            _fromStop = Stations.Min(s => new Spot(s.X, s.Y).To(Rules.WantedStop));
            _problems.Add(new Problem("No station in Arabianranta", Rules.WantedStop));
        }

        if (Homes < Rules.HomesWanted)
        {
            _problems.Add(new Problem(string.Create(CultureInfo.InvariantCulture, $"Only {Homes:N0} homes near a station, and the city wants {Rules.HomesWanted:N0}")));
        }

        if (Cost > Budget)
        {
            _problems.Add(new Problem($"€{Cost - Budget:0} million over the budget"));
        }
    }

    private void FindBuildings()
    {
        var hit = new Dictionary<int, SiteBuilding>();
        var runs = Runs(i =>
        {
            var inTheWay = _site.InTheWay(_at[i].X, _at[i].Y).ToList();
            inTheWay.ForEach(b => hit[b.Index] = b);
            _inBuildings += inTheWay.Count > 0 ? Step : 0;
            return inTheWay.Count > 0 ? "building" : null;
        }, gap: 150);

        foreach (var run in runs)
        {
            var middle = _at[(run.From + run.To) / 2];
            var buildings = hit.Values.Where(b => _at[run.From..(run.To + 1)].Any(p => Geo.DistanceToRings(b.Rings, p.X, p.Y) <= Rules.DeckHalfWidth + Rules.BesideBuildings)).ToList();
            var place = _site.PlaceNear(middle.X, middle.Y);
            _problems.Add(new Problem(buildings.Count == 1 ? $"The line runs through {buildings[0].Describe} in {place}" : $"The line runs through {buildings.Count} buildings in {place}", new Spot(middle.X, middle.Y)));
        }

        InTheWay = [.. hit.Keys.Order()];
    }

    private static string Where(SiteArea? area) => area == null ? "on a street, a track or a building"
        : area.IsBirdBay ? "in the protected bird bay"
        : area.Kind == "natura" ? "in the protected river" : "in a nature reserve";

    /// <summary>Stretches of the line for which something holds, with gaps shorter than the given metres closed.</summary>
    private List<(int From, int To)> Runs(Func<int, string?> holds, double gap = 0)
    {
        var runs = new List<(int From, int To)>();

        for (var i = 0; i < _at.Length; i++)
        {
            if (holds(i) == null)
            {
                continue;
            }

            if (runs.Count > 0 && _at[i].Ch - _at[runs[^1].To].Ch <= Math.Max(gap, Step * 1.5))
            {
                runs[^1] = (runs[^1].From, i);
            }
            else
            {
                runs.Add((i, i));
            }
        }

        return runs;
    }
}
