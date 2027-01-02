/// <summary>Makes sure that a new track can be raced on: the computer driver in drive.js completes it first.</summary>
public static class Proof
{
    private const int MostTries = 12;
    private const int TangledTries = 4;

    // The tightest corner, in metres to its middle
    private const double Tightest = 15;

    // Metres between two parts of the road with their walls, and between a bridge and the road below it
    private const double Apart = 5;
    private const double BridgeHeight = 6.5;

    /// <summary>Makes a track rounder until the driver completes a clean lap.</summary>
    /// <exception cref="InvalidOperationException">The track still can't be driven after several tries.</exception>
    public static Road Find(Track track)
    {
        for (var turn = 1; ; turn++)
        {
            var road = new Road(track);
            var problem = WhyNotRace(road);

            if (problem == null)
            {
                return road;
            }

            if (turn == MostTries)
            {
                throw new InvalidOperationException($"Track {track.Id} can't be raced on after {MostTries} tries: {problem}");
            }

            track = turn == TangledTries ? TrackRules.Untangle(track) : TrackRules.Tame(track);
        }
    }

    /// <returns>What is wrong with a track, or null when it is fit to race on.</returns>
    public static string? WhyNotRace(Road road) => WhyNotBuild(road) ?? WhyNotComplete(road.TryOut());

    public static string? WhyNotComplete(TrialLap lap) =>
        !lap.IsDone ? "The driver did not complete the lap." :
        lap.Crashes > 0 || lap.Walls > 2 ? "The driver hit the wall." :
        lap.Slowest < 12 ? "The driver nearly had to stop." : null;

    private static string? WhyNotBuild(Road road)
    {
        var (x, z, y, half, bend) = (road.Numbers("x"), road.Numbers("z"), road.Numbers("y"), road.Numbers("half"), road.Numbers("bend"));

        if (bend.Any(b => Math.Abs(b) > 1 / Tightest))
        {
            return "A corner is too tight.";
        }

        // Every third point is close enough to see where two parts of the road meet
        var n = road.Points;
        var near = (int)(65 / (road.Length / n));

        for (var i = 0; i < n; i += 3)
        {
            for (var j = i + near; j < n; j += 3)
            {
                if (n - (j - i) < near || Math.Abs(y[i] - y[j]) >= BridgeHeight)
                {
                    continue;
                }

                var room = half[i] + half[j] + 2 * 3.2 + Apart;
                var (dx, dz) = (x[i] - x[j], z[i] - z[j]);

                if (dx * dx + dz * dz < room * room)
                {
                    return "Two parts of the road are too close.";
                }
            }
        }

        return null;
    }
}
