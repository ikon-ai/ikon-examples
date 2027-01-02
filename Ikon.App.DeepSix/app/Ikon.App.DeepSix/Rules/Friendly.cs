/// <summary>What may be said aloud to everybody on board.</summary>
public static class Friendly
{
    // A boat in danger is the whole game, so a captain may shout about fire and depth charges. Everything else has to be harmless
    private static readonly Dictionary<string, double> Limits = new() { ["violence"] = 0.8 };

    private const double Limit = 0.35;

    /// <param name="scores">What a moderation model found, from 0 to 1. An answer without any score is no check, and a score that is not a number passes nothing.</param>
    public static bool MayShow(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count > 0 && found.All(s => s.Score < Limits.GetValueOrDefault(s.Category, Limit));
    }
}
