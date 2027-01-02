/// <summary>What may be shown or said to everybody in a room.</summary>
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
