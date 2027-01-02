/// <summary>What may reach the others at a table: a line, its translation, a note, a name.</summary>
public static class Moderation
{
    /// <param name="scores">The categories of the safety model, each from 0 to 1.</param>
    /// <returns>
    /// True when every score is under its limit and false when one is not. Null when the answer can't be judged, because it has no category or a
    /// score that is no number: that text was not checked, which is never a pass.
    /// </returns>
    public static bool? IsFine(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();

        if (found.Count == 0 || found.Any(s => !double.IsFinite(s.Score) || s.Score < 0))
        {
            return null;
        }

        return found.All(s => s.Score < Limit(s.Category));
    }

    // People at a dinner table talk about illness, war, hunting and wine, so the limits for those are higher. The limits for threats and hate are lower
    private static double Limit(string category) => category switch
    {
        "sexual/minors" => 0.1,
        "harassment/threatening" or "hate/threatening" => 0.3,
        "hate" => 0.4,
        "illicit" or "violence" => 0.8,
        _ => 0.5,
    };
}
