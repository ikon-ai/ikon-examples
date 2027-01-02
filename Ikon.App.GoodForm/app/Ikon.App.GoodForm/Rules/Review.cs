/// <summary>What changed between the first reps of a set and the last.</summary>
public enum ChangeKind
{
    /// <summary>A fault that the first reps did not have and the last ones did.</summary>
    CameIn,
    Shallower,
    Slower,
    Faster,
    ScoreFell,

    /// <summary>Nothing changed enough to say so.</summary>
    Steady,
}

/// <param name="From">The mean over the first reps: degrees of travel, seconds, or score.</param>
/// <param name="To">The same over the last reps.</param>
/// <param name="Rep">For a fault that came in, the first rep that had it.</param>
public sealed record Change(ChangeKind Kind, Fault? Fault = null, double From = 0, double To = 0, int Rep = 0);

/// <summary>A finished set, as numbers.</summary>
/// <param name="NotCounted">Tries that did not go far enough to be reps.</param>
/// <param name="Lost">Reps nobody saw the end of.</param>
/// <param name="Held">Seconds a hold lasted.</param>
/// <param name="Score">The mean of the reps' scores.</param>
/// <param name="Best">The number of the best rep, or 0 without reps.</param>
/// <param name="Worst">The number of the worst rep, or 0 with fewer than two.</param>
/// <param name="Main">The fault that cost the most over the whole set, which is the one to practise.</param>
/// <param name="MainCount">In how many reps it was.</param>
/// <param name="Unjudged">What could not be judged in any rep.</param>
public sealed record SetReview(
    Movement Movement, int NotCounted, int Lost, double Held, int Score, int Best, int Worst, Fault? Main, int MainCount,
    IReadOnlyList<Change> Changes, IReadOnlyList<Fault> Unjudged, IReadOnlyList<Rep> Reps);

public static class Reviewing
{
    /// <summary>With fewer reps than this, the first and the last are too few to compare.</summary>
    public const int FewestToCompare = 4;

    public static SetReview Review(Movement movement, IReadOnlyList<Rep> reps, int notCounted, int lost, double held)
    {
        var spec = MoveRules.Of(movement);

        if (reps.Count == 0)
        {
            return new SetReview(movement, notCounted, lost, held, 0, 0, 0, null, 0, [], [], []);
        }

        var best = reps.MaxBy(r => (r.Score, -r.No))!;
        var worst = reps.MinBy(r => (r.Score, -r.No))!;
        var order = spec.Faults.ToList();
        var costs = reps.SelectMany(r => r.Faults).GroupBy(f => f.Fault).Select(g => (Fault: g.Key, Cost: g.Sum(f => Scoring.Cost(spec, f)), Count: g.Count())).ToList();
        var main = costs.OrderByDescending(c => c.Cost).ThenBy(c => order.IndexOf(c.Fault)).Select(c => ((Fault, int)?)(c.Fault, c.Count)).FirstOrDefault();
        var unjudged = order.Where(f => reps.All(r => r.Unjudged.Contains(f))).ToList();

        return new SetReview(
            movement, notCounted, lost, held, (int)Math.Round(reps.Average(r => r.Score)), best.No, reps.Count > 1 ? worst.No : 0,
            main?.Item1, main?.Item2 ?? 0, Changes(spec, reps), unjudged, reps);
    }

    /// <summary>Compares the first third of the reps with the last third.</summary>
    private static IReadOnlyList<Change> Changes(MoveSpec spec, IReadOnlyList<Rep> reps)
    {
        if (reps.Count < FewestToCompare)
        {
            return [];
        }

        var third = Math.Max(1, reps.Count / 3);
        var (early, late) = (reps.Take(third).ToList(), reps.Skip(reps.Count - third).ToList());
        var changes = new List<Change>();

        foreach (var fault in spec.Faults)
        {
            if (!early.Any(r => r.Has(fault)) && late.Count(r => r.Has(fault)) * 2 >= late.Count && late.Any(r => r.Has(fault)))
            {
                changes.Add(new Change(ChangeKind.CameIn, fault, Rep: reps.First(r => r.Has(fault)).No));
            }
        }

        if (!spec.IsHold)
        {
            var (deepEarly, deepLate) = (early.Average(r => r.Peak), late.Average(r => r.Peak));

            if (deepEarly - deepLate >= 6)
            {
                changes.Add(new Change(ChangeKind.Shallower, From: deepEarly, To: deepLate));
            }

            var (timeEarly, timeLate) = (early.Average(r => r.Seconds), late.Average(r => r.Seconds));

            if (Math.Abs(timeLate - timeEarly) >= 0.4 && (timeLate >= timeEarly * 1.25 || timeLate <= timeEarly * 0.75))
            {
                changes.Add(new Change(timeLate > timeEarly ? ChangeKind.Slower : ChangeKind.Faster, From: timeEarly, To: timeLate));
            }
        }

        var (scoreEarly, scoreLate) = (early.Average(r => r.Score), late.Average(r => r.Score));

        if (scoreEarly - scoreLate >= 8)
        {
            changes.Add(new Change(ChangeKind.ScoreFell, From: scoreEarly, To: scoreLate));
        }

        return changes.Count > 0 ? changes : [new Change(ChangeKind.Steady)];
    }
}

/// <summary>What a replay shows besides the joints.</summary>
public static class Replays
{
    /// <summary>For each frame of a replay the angles the movement shows, left then right, as 16-bit tenths of a degree. -1 where an angle is not seen.</summary>
    public static byte[] Angles(MoveSpec spec, ReadOnlySpan<byte> clip)
    {
        var frames = Track.Decode(clip) ?? [];
        var bytes = new byte[frames.Count * spec.Angles.Count * 4];
        var at = 0;

        foreach (var frame in frames)
        {
            var pose = new Pose(frame.T, frame.Joints, frame.Seen, Vec3.PictureUp);

            foreach (var angle in spec.Angles)
            {
                foreach (var value in new[] { pose.Angle(angle.A, angle.At, angle.C), pose.Angle(Engine.Mirror(angle.A), Engine.Mirror(angle.At), Engine.Mirror(angle.C)) })
                {
                    BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(at), value is { } degrees ? (short)Math.Round(degrees * 10) : (short)-1);
                    at += 2;
                }
            }
        }

        return bytes;
    }
}
