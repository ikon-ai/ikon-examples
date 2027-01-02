/// <summary>A business in a person's own list.</summary>
/// <param name="Day">When the person last used it.</param>
public sealed record Listed(string Room, string Name, DateOnly Day)
{
    public const int Most = 24;

    /// <summary>The list with this one first, and without those whose room is gone by now.</summary>
    public static IReadOnlyList<Listed> Put(IEnumerable<Listed> all, Listed first) => [first, .. Fresh(all, first.Day).Where(m => m.Room != first.Room).Take(Most - 1)];

    public static IEnumerable<Listed> Fresh(IEnumerable<Listed> all, DateOnly today) => all.Where(m => today.DayNumber - m.Day.DayNumber <= Cabinet.Lifetime.Days);
}
