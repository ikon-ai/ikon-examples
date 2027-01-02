/// <summary>What is fit for a meadow that anybody with the link can open.</summary>
public static class Friendly
{
    /// <returns>False also for an answer without scores, and for a score that is no number: what nobody scored was not checked.</returns>
    public static bool Is(IEnumerable<(string Category, double Score)> scores)
    {
        var all = scores.ToList();
        return all.Count > 0 && all.All(s => s.Score < s.Category switch
        {
            // A drawn monster with teeth and red crayon scores high here
            "violence" => 0.85,
            "violence/graphic" or "self-harm" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.6,
            _ => 0.35,
        });
    }
}
