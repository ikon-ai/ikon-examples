/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A model's wording for one set: its lines for the coach, the words after the set, and the checks of both.</summary>
    Wording,

    /// <summary>A line a model wrote, spoken. The ready lines are kept as sound and cost nothing after their first time.</summary>
    Voice,
}

/// <summary>How much of it one person gets in a day. A long training day stays well below.</summary>
public static class Allowance
{
    public static int Most(Costly what) => what == Costly.Wording ? 30 : 240;

    /// <param name="used">How many they have used today, this one included.</param>
    public static bool IsWithin(Costly what, int used) => used <= Most(what);
}

/// <summary>What a model wrote may be shown and said only when a safety model has looked at it.</summary>
public static class Friendly
{
    private const double Limit = 0.35;

    /// <param name="scores">What a moderation model found, from 0 to 1. An answer without any score is no check, and a score that is not a number passes nothing.</param>
    public static bool MayShow(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count > 0 && found.All(s => s.Score < Limit);
    }
}
