/// <summary>What may be shown to everybody at a ring.</summary>
public static class Friendly
{
    public const int LongestName = 16;

    // Friendly fighting is the whole game, so words about it are fine. Everything else has to be harmless
    private static readonly Dictionary<string, double> Limits = new() { ["harassment"] = 0.85, ["violence"] = 0.8 };

    // A name is not about the fight, so a teasing one is refused
    private static readonly Dictionary<string, double> LimitsOfNames = new() { ["violence"] = 0.8 };

    private const double Limit = 0.35;

    /// <param name="scores">What a moderation model found, from 0 to 1.</param>
    public static bool MayShow(IEnumerable<(string Category, double Score)> scores, bool isName = false) => scores.All(s => s.Score < (isName ? LimitsOfNames : Limits).GetValueOrDefault(s.Category, Limit));

    /// <summary>A name without signs that would break a line or hide something. Empty when nothing is left.</summary>
    public static string Name(string typed)
    {
        var kept = new string([.. typed.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'')]);
        kept = Regex.Replace(kept, " +", " ").Trim();
        return kept.Length > LongestName ? kept[..LongestName].Trim() : kept;
    }
}
