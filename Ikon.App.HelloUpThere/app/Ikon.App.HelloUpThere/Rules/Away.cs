/// <summary>What goes on while nobody looks.</summary>
public static class Away
{
    /// <summary>Shorter than this and nothing is told, because nobody was really gone.</summary>
    public static readonly TimeSpan Short = TimeSpan.FromMinutes(10);

    private const double HoursPerDay = 3;
    private const double MostDays = 4;
    private const double Morning = 8.8;

    /// <summary>Lets the world go on for a while, a day for every few hours and never more than a few, and stops in the morning light.</summary>
    /// <returns>Up to three sentences on what happened, the weightiest first.</returns>
    public static IReadOnlyList<string> Pass(World world, TimeSpan away)
    {
        if (away < Short)
        {
            return [];
        }

        var since = world.Time;
        Prayers.Close(world);
        var until = world.Time + Math.Min(MostDays, away.TotalHours / HoursPerDay) * World.DayLength;

        while (world.Time < until || Math.Abs(world.Hour - Morning) > 0.2)
        {
            Life.Step(world, 0.5, isWatched: false);
        }

        world.Cues.Clear();
        world.PrayerAfter = world.Time + 3;
        return [.. world.Story.Where(h => h.Time > since).OrderByDescending(h => h.Weight).ThenByDescending(h => h.Time).DistinctBy(h => (h.Who, h.Sign)).Take(3).Select(h => h.Text)];
    }

    /// <summary>Who tells it: whoever trusts this god most and is awake.</summary>
    public static Person Teller(World world, string god) => world.People.Where(p => p.Doing != Doing.Sleep && p.HeldBy.Length == 0).DefaultIfEmpty(world.Find(Cast.Kip)).MaxBy(p => p.Trust.GetValueOrDefault(god) * 10 + p.Memories.Count(m => m.God == god))!;

    /// <summary>The words when the AI has none.</summary>
    public static string Tell(IReadOnlyList<string> what) => what.Count == 0
        ? "You're back! Nothing happened. We talked about you a little."
        : $"You're back! Here is what you missed. {string.Join(". ", what.Take(2))}.";
}
