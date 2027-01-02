/// <summary>What costs money and is counted for each person and day.</summary>
public enum Paid
{
    /// <summary>One agent of the crew is woken, or the master is asked.</summary>
    Turn,

    /// <summary>The two names of a tree are checked, when it is shared or first put in the gallery.</summary>
    Share,
}

/// <summary>How much of what costs money one person can cause in a day (UTC).</summary>
public static class Allowance
{
    // About two hours of growing with a busy crew
    public const int TurnsPerDay = 400;
    public const int SharesPerDay = 10;

    public static int Limit(Paid what) => what == Paid.Turn ? TurnsPerDay : SharesPerDay;

    /// <param name="used">How many the person has used today, this one included.</param>
    /// <returns>What to tell the person, or null when this one is still within the day's limit.</returns>
    public static string? WhyNot(Paid what, int used) => used <= Limit(what) ? null : what switch
    {
        Paid.Turn => "Your crew has done its work for today and is back tomorrow. The tree still grows, and you can cut it yourself.",
        _ => $"You have shared {SharesPerDay} times today. You can share again tomorrow.",
    };
}
