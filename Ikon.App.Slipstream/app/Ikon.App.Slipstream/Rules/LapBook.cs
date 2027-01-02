/// <summary>What a lap is worth to the person who drove it.</summary>
public enum LapWorth
{
    Nothing,

    /// <summary>Their best of this race so far.</summary>
    OwnBest,

    /// <summary>Also faster than the best lap on the track.</summary>
    TrackBest,
}

/// <summary>The laps of one race. Each person's best is worth keeping, and not only a lap that beats everybody: the best one on a track can be deleted with its driver.</summary>
public sealed class LapBook(int cars)
{
    private readonly double[] _best = new double[cars];
    private readonly double[] _own = new double[cars];

    /// <summary>The best lap of each car in this race, in seconds, or 0. A lap that a computer drove a part of counts here.</summary>
    public IReadOnlyList<double> Best => _best;

    /// <param name="isOwn">A person drove all of the lap.</param>
    /// <param name="trackBest">Seconds, or null when nobody has a lap on the track.</param>
    public LapWorth Count(int seat, double time, bool isOwn, double? trackBest)
    {
        _best[seat] = _best[seat] > 0 ? Math.Min(_best[seat], time) : time;

        if (!isOwn || (_own[seat] > 0 && time >= _own[seat]))
        {
            return LapWorth.Nothing;
        }

        _own[seat] = time;
        return time < (trackBest ?? double.MaxValue) ? LapWorth.TrackBest : LapWorth.OwnBest;
    }
}
