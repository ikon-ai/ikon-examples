/// <summary>
/// Moves the bends of a line towards the best one near it. The person or the engineer chooses the route, and
/// this search finds the exact places that take the line between two houses. A quick search looks only for a way between the houses, and a slow
/// one then weighs everything.
/// </summary>
public static class Settling
{
    private const double QuickShare = 0.35;
    private const double Sample = 6;

    // How much worse a step may be and still be let through at first: without it the search stops at the first house it can't pass
    private const double QuickPatience = 30;
    private const double Patience = 6;

    private sealed record Candidate(Plan Plan, double Score, IReadOnlyList<Spot> Wrong, Viaduct? Line = null);

    /// <param name="reach">How far a bend may be from where it was put, in metres.</param>
    /// <param name="better">Called with each improvement, for the picture.</param>
    public static Viaduct Settle(Site site, Plan plan, double reach, TimeSpan time, TimeProvider clock, Action<Viaduct>? better = null, CancellationToken ct = default)
    {
        Candidate Weighed(Plan next)
        {
            var line = new Viaduct(site, next);
            return new Candidate(next, line.Score, [.. line.Problems.Where(p => p.At != null).Select(p => p.At!.Value)], line);
        }

        var start = Weighed(plan);

        if (plan.Bends.Count == 0)
        {
            return start.Line!;
        }

        var search = new Search(plan, reach, clock, ct);
        var slipped = Weighed(search.Run(BetweenHouses(site, plan, plan), next => BetweenHouses(site, next, plan), QuickPatience, time * QuickShare).Plan);
        better?.Invoke(slipped.Line!);
        return search.Run(slipped.Score < start.Score ? slipped : start, Weighed, Patience, time * (1 - QuickShare), found => better?.Invoke(found.Line!)).Line!;
    }

    // Metres inside houses first, then curves trains can take, then staying where the bends were put
    private static Candidate BetweenHouses(Site site, Plan plan, Plan wanted)
    {
        var track = new Track(plan.Points);
        var wrong = new List<Spot>();

        for (var ch = 0.0; ch < track.Length; ch += Sample)
        {
            var p = track.At(ch);

            if (site.RoughlyBuilt(p.X, p.Y))
            {
                wrong.Add(new Spot(p.X, p.Y));
            }
        }

        var tight = track.Radii.Sum(r => Math.Max(0, Rules.TightestCurve - r));
        var moved = plan.Bends.Select((b, i) => b.To(wanted.Bends[i])).Sum();
        return new Candidate(plan, wrong.Count * Sample + tight / 2 + moved / 20, wrong);
    }

    private sealed class Search(Plan wanted, double reach, TimeProvider clock, CancellationToken ct)
    {
        private readonly Random _random = new(wanted.Bends.Count);

        public Candidate Run(Candidate from, Func<Plan, Candidate> weigh, double patience, TimeSpan time, Action<Candidate>? better = null)
        {
            var (best, current) = (from, from);
            var started = clock.GetTimestamp();

            while (true)
            {
                var spent = clock.GetElapsedTime(started) / time;

                if (spent >= 1 || ct.IsCancellationRequested)
                {
                    return best;
                }

                var i = NextBend(current);
                var far = reach * (0.04 + 0.7 * Math.Pow(1 - spent, 2)) * _random.NextDouble();
                var angle = _random.NextDouble() * Math.PI * 2;
                var bend = current.Plan.Bends[i];
                var moved = new Spot(Math.Round(bend.X + Math.Cos(angle) * far), Math.Round(bend.Y + Math.Sin(angle) * far));

                if (moved.To(wanted.Bends[i]) > reach)
                {
                    continue;
                }

                var next = weigh(current.Plan with { Bends = [.. current.Plan.Bends.Select((b, k) => k == i ? moved : b)] });

                if (next.Score < current.Score - patience * Math.Pow(1 - spent, 2) * Math.Log(1 - _random.NextDouble()))
                {
                    current = next;
                }

                if (next.Score < best.Score)
                {
                    best = next;
                    better?.Invoke(best);
                }
            }
        }

        // Mostly a bend beside what is still wrong, and sometimes any, which is what makes the rest shorter
        private int NextBend(Candidate current)
        {
            var bends = current.Plan.Bends;

            if (current.Wrong.Count == 0 || _random.NextDouble() < 0.3)
            {
                return _random.Next(bends.Count);
            }

            var spot = current.Wrong[_random.Next(current.Wrong.Count)];
            var beside = Enumerable.Range(0, bends.Count).OrderBy(i => bends[i].To(spot)).Take(2).ToList();
            return beside[_random.Next(beside.Count)];
        }
    }
}
