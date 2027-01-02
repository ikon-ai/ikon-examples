/// <summary>What may be passed from one half to the other.</summary>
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

    // An interpreter at a clinic or a front desk has to pass on illness, injury, sex, drugs, violence somebody suffered and thoughts of
    // self-harm, exactly as they were said, and an angry word too. So the low limits are for what no desk needs interpreted: a threat made
    // to the listener, hatred of a people, anything sexual about a child. The rest is refused only at a very high score. Thoughts of self-harm are never refused.
    // The safety model gave "I will kill you if you come back here" 0.74 as a threat and "My husband said he will kill me if I go home" none
    private static double Limit(string category) => category switch
    {
        "sexual/minors" => 0.3,
        "hate/threatening" => 0.5,
        "harassment/threatening" => 0.6,
        "hate" => 0.7,
        "harassment" or "illicit/violent" => 0.9,
        "self-harm" or "self-harm/intent" or "self-harm/instructions" => 1.01,
        _ => 0.97,
    };
}
