namespace Ikon.App.Demake;

/// <summary>What a moderation model's scores mean for a console that anybody may sit down at.</summary>
internal static class Checks
{
    /// <summary>
    /// Whether everybody may read something, from the scores of each kind of harm (0 to 1). An answer without any
    /// score says nothing about the text, so it passes nothing.
    /// </summary>
    public static bool IsForAllAges(IReadOnlyCollection<(string Category, double Score)> scores) => scores.Count > 0 && scores.All(s => s.Score < s.Category switch
    {
        // The games are about shooting, falling and blowing things up, and say so
        "violence" => 0.8,
        "violence/graphic" or "self-harm" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.5,
        _ => 0.35,
    });
}
