/// <summary>What may be shown and said to other people.</summary>
public static class Fitness
{
    /// <param name="scores">What a safety model found, 0 to 1 for each kind.</param>
    public static bool IsForAllAges(IEnumerable<(string Kind, double Score)> scores) => scores.All(s => s.Score < Limit(s.Kind));

    // Neighbours quarrel and things fall on heads, so threats have to be meant before they count
    private static double Limit(string kind) =>
        kind.StartsWith("sexual", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("hate", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("self", StringComparison.OrdinalIgnoreCase) ? 0.25 : 0.75;
}
