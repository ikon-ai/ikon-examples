/// <summary>One person's result in one race of a room, as it is kept.</summary>
/// <param name="Crashes">How many times they crashed in each corner, by its number.</param>
public sealed record PastResult(Guid RaceId, DateTime At, string TrackId, string UserId, string Name, int Seat, int Place, int Points, IReadOnlyDictionary<int, int> Crashes);

/// <summary>A person's line in the season table.</summary>
public sealed record Standing(string UserId, string Name, int Points, int Wins, int Races);

/// <summary>What a room remembers. Everything is worked out from the results that are kept.</summary>
public sealed record Season(IReadOnlyList<PastResult> Results)
{
    public static Season Empty { get; } = new([]);

    public Season Rename(string userId, string name) => new([.. Results.Select(r => r.UserId == userId ? r with { Name = HeatRules.CleanName(name, r.Seat) } : r)]);

    public Season Without(string userId) => new([.. Results.Where(r => r.UserId != userId)]);

    public IReadOnlyList<Standing> Table =>
        [.. Results.GroupBy(r => r.UserId).Select(g => new Standing(g.Key, g.MaxBy(r => r.At)!.Name, g.Sum(r => r.Points), g.Count(r => r.Place == 1), g.Count())).OrderByDescending(s => s.Points).ThenByDescending(s => s.Wins).ThenBy(s => s.Name)];

    public int CrashesToday(string userId, string trackId, int turn, DateTime now) =>
        Results.Where(r => r.UserId == userId && r.TrackId == trackId && r.At.Date == now.Date).Sum(r => r.Crashes.GetValueOrDefault(turn));

    public int WinsToday(string userId, DateTime now) => Results.Count(r => r.UserId == userId && r.Place == 1 && r.At.Date == now.Date);

    /// <summary>How many races both people were in, and how many of them the first one won against the other.</summary>
    public (int Races, int Ahead) Between(string userId, string otherId)
    {
        var pairs = Results.Where(r => r.UserId == userId).Join(Results.Where(r => r.UserId == otherId), a => a.RaceId, b => b.RaceId, (a, b) => a.Place < b.Place).ToList();
        return (pairs.Count, pairs.Count(isAhead => isAhead));
    }
}
