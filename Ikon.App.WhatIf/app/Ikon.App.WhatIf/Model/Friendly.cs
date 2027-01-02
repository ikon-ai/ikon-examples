/// <summary>What is fit for others in the room and for those who open a copy.</summary>
public static class Friendly
{
    public static bool Is(IEnumerable<(string Category, double Score)> scores) => scores.All(s => s.Score < s.Category switch
    {
        // A butcher or a boxing gym scores high here
        "violence" => 0.85,
        "violence/graphic" or "self-harm" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.6,
        _ => 0.35,
    });
}
