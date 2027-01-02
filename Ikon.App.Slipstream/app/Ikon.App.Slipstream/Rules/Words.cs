/// <summary>What may be shown and said to other people.</summary>
public static class Words
{
    /// <summary>What a track is called when its own name can't be used.</summary>
    public const string PlainTrack = "Mystery Track";

    /// <returns>The name that others see: a number until the person's own name has been checked.</returns>
    public static string NameFor(string? name, bool isChecked, int seat) => HeatRules.CleanName(isChecked ? name : "", seat);

    /// <param name="scores">What a safety model found, 0 to 1 for each kind.</param>
    public static bool IsForAllAges(IEnumerable<(string Kind, double Score)> scores) => scores.All(s => s.Score < Limit(s.Kind));

    // Racing talk is full of crashes and attacks, so those have to be meant before they count
    private static double Limit(string kind) =>
        kind.StartsWith("sexual", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("hate", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("self", StringComparison.OrdinalIgnoreCase) ? 0.25 : 0.75;
}
