/// <summary>What the AI may write in a call. The words of people are shown as they were said, because everybody there heard them.</summary>
public static class Moderation
{
    /// <param name="scores">The categories of the safety model, each from 0 to 1.</param>
    public static bool IsFine(IEnumerable<(string Category, double Score)> scores) => scores.All(s => s.Score < Limit(s.Category));

    // Work has complaints, accidents and medicine in it, so those need more than a hint
    private static double Limit(string category) => category switch
    {
        "sexual/minors" => 0.1,
        "illicit" or "violence" => 0.8,
        "harassment" => 0.6,
        "self-harm" or "self-harm/intent" or "self-harm/instructions" or "violence/graphic" => 0.45,
        _ => 0.35,
    };
}
