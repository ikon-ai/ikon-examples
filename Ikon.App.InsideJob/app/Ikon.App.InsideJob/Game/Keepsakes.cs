/// <summary>A talk with a guard on some night.</summary>
/// <param name="Building">Id of the building.</param>
/// <param name="Said">The person's first words that night, or nothing.</param>
public sealed record Met(string Building, string Guard, string Said, bool WasBelieved)
{
    /// <summary>The room where it was said. The words stay among those who heard them.</summary>
    public string Room { get; init; } = "";
}

/// <summary>What stays from one night to the next: the guards remember a person, and a person keeps their buildings.</summary>
public sealed record Keepsakes(string Name, IReadOnlyList<Met> Met, IReadOnlyList<Blueprint> Made)
{
    private const int MostMet = 40;
    private const int MostMade = 8;

    public static Keepsakes None { get; } = new("", [], []);

    /// <summary>Whether the name has passed both checks. Until then others see a ready name.</summary>
    public bool IsNameChecked { get; init; }

    /// <summary>The day of the last visit, as <see cref="DateOnly.DayNumber"/>. Writing it keeps the file from growing old.</summary>
    public int UsedOn { get; init; }

    /// <summary>The name that others may see, or nothing.</summary>
    public string ShownName => IsNameChecked ? Name : "";

    public bool IsEmpty => Name.Length == 0 && Met.Count == 0 && Made.Count == 0;

    public Keepsakes Remember(Met met) => this with { Met = [.. Met.TakeLast(MostMet - 1), met] };

    public Keepsakes Add(Blueprint blueprint) => this with { Made = [blueprint, .. Made.Where(b => b.Id != blueprint.Id).Take(MostMade - 1)] };

    /// <summary>Whether a guard may repeat the words. A new crew never hears what was said in another room.</summary>
    public static bool MayQuote(Met met, string room, int people) => people <= 1 || met.Room.Length > 0 && met.Room == room;

    /// <summary>How a guard greets somebody they have met before, or null.</summary>
    public static string? Greeting(Met? met, bool mayQuote) =>
        met == null ? null :
        met.Said is not { Length: > 0 } ? "You again! Have you found your tongue since last time?" :
        !mayQuote ? "You again! And what is it tonight?" :
        met.WasBelieved ? $"I know you! Last time you told me: “{met.Said}” And tonight?" : $"You again! “{met.Said.TrimEnd('.')}”, you said last time. What is it tonight?";
}
