/// <summary>
/// Proves that the job in a building can be done alone, unseen and without talking to a guard: it lets the guards walk their rounds and looks for a way
/// through them, square by square and moment by moment.
/// </summary>
public static class Proof
{
    private const float Moment = 0.4f;
    private const int MostMoments = 750;

    /// <param name="Way">Where to be at each moment, <see cref="Moment"/> seconds apart.</param>
    public sealed record Found(float Seconds, IReadOnlyList<Spot> Way);

    /// <returns>Null when there is no way.</returns>
    public static Found? Find(Plan plan)
    {
        var rounds = Watch(plan);
        var goal = plan.Goal.Spot;
        var to = Search(plan, rounds, plan.Start, 0, goal);

        if (to == null)
        {
            return null;
        }

        // A breath to put the thing down or pick it up
        var back = Search(plan, rounds, to[^1], to.Count + 2, plan.Start);
        return back == null ? null : new Found((to.Count + back.Count) * Moment, [.. to, .. back]);
    }

    /// <summary>For each moment, whether each square of each floor is seen by a guard.</summary>
    private static bool[][] Watch(Plan plan)
    {
        var job = new Job(plan, seed: 1);
        var squares = plan.Width * plan.Depth;
        var seen = new bool[MostMoments][];

        for (var moment = 0; moment < MostMoments; moment++)
        {
            var now = new bool[squares * plan.Floors];

            foreach (var guard in job.Guards)
            {
                var floor = guard.At.Floor;
                var (x, z, far) = ((int)guard.At.X, (int)guard.At.Z, (int)Feel.SeesInLight + 1);

                for (var i = Math.Max(0, z - far); i <= Math.Min(plan.Depth - 1, z + far); i++)
                {
                    for (var k = Math.Max(0, x - far); k <= Math.Min(plan.Width - 1, x + far); k++)
                    {
                        var square = i * plan.Width + k;
                        now[floor * squares + square] |= plan.IsOpen(floor, k, i) && job.Sight(guard, plan.MiddleOf(floor, square)) > 0;
                    }
                }
            }

            seen[moment] = now;

            // Small steps, as in a real job
            for (var i = 0; i < 4; i++)
            {
                job.Step(Moment / 4);
            }
        }

        return seen;
    }

    private static List<Spot>? Search(Plan plan, bool[][] seen, Spot from, int start, Spot to)
    {
        var squares = plan.Width * plan.Depth;
        var before = new Dictionary<(int Moment, int Place), (int Moment, int Place)>();
        var open = new List<int>?[MostMoments + 20];
        var first = from.Floor * squares + plan.SquareOf(from);
        var stairs = plan.Uses.Where(u => u.Kind == UseKind.Stairs).Select(u => plan.SquareOf(plan.NearestOpen(u.Spot))).ToArray();
        open[Math.Min(start, MostMoments)] = [first];

        for (var moment = start; moment < MostMoments; moment++)
        {
            foreach (var place in open[moment] ?? [])
            {
                var (floor, square) = (place / squares, place % squares);

                if (floor == to.Floor && plan.MiddleOf(floor, square).To(to) < 1.2f && plan.Sees(plan.MiddleOf(floor, square), to, _ => true))
                {
                    return Trace(plan, before, (moment, place), (start, first));
                }

                Go(moment, place, place, 1);

                foreach (var next in plan.StepsFrom(floor, square, throughLocks: true))
                {
                    var door = plan.DoorBetween(floor, square, next);
                    var isLocked = door >= 0 && plan.Doors[door].Kind == DoorKind.Locked;
                    Go(moment, place, floor * squares + next, isLocked ? 1 + (int)MathF.Ceiling(Feel.SecondsToPick / Moment) : 1);
                }

                if (stairs.Length > 0 && square == stairs[floor])
                {
                    for (var other = 0; other < plan.Floors; other++)
                    {
                        if (other != floor)
                        {
                            Go(moment, place, other * squares + stairs[other], 1 + (int)MathF.Ceiling(Feel.SecondsOnStairs / Moment));
                        }
                    }
                }
            }
        }

        return null;

        void Go(int moment, int place, int next, int takes)
        {
            var then = moment + takes;

            if (then >= MostMoments || before.ContainsKey((then, next)) || seen[then][next] && !IsHome(next))
            {
                return;
            }

            // Stands before a lock or on the stairs until then
            for (var i = moment + 1; i < then; i++)
            {
                if (seen[i][place])
                {
                    return;
                }
            }

            before[(then, next)] = (moment, place);
            (open[then] ??= []).Add(next);
        }

        bool IsHome(int place) => place < squares && plan.MiddleOf(0, place).To(plan.Start) < 2;
    }

    private static List<Spot> Trace(Plan plan, Dictionary<(int, int), (int, int)> before, (int Moment, int Place) end, (int, int) start)
    {
        var squares = plan.Width * plan.Depth;
        var way = new List<Spot>();

        for (var at = end; ; at = before[at])
        {
            way.Add(plan.MiddleOf(at.Place / squares, at.Place % squares));

            if (at == start || !before.ContainsKey(at))
            {
                break;
            }
        }

        way.Reverse();
        return way;
    }
}
