/// <summary>What may be shown. The AI checks give scores and answers, and the limits are here.</summary>
public static partial class Checks
{
    /// <summary>
    /// Whether everybody may see something, from the scores (0 to 1) of a moderation model. Silly threats score high on plain violence, so only the rest
    /// of the categories are strict.
    /// </summary>
    public static bool IsForAllAges(IEnumerable<(string Category, double Score)> scores) => scores.All(s => s.Score < s.Category switch
    {
        "violence" => 0.8,
        "violence/graphic" or "self-harm" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.5,
        _ => 0.3,
    });

    /// <summary>Things nobody may put in a real person's mouth, whatever a model says: addresses, long numbers and links.</summary>
    public static bool IsPrivate(string text) => Contact().IsMatch(text);

    /// <summary>The drafts that a guard let through. An answer that doesn't fit the question put to it lets nothing through.</summary>
    public static IReadOnlyList<string> Allowed(IReadOnlyList<string> drafts, IReadOnlyList<bool>? isFine) =>
        isFine?.Count == drafts.Count ? [.. drafts.Where((_, i) => isFine[i])] : [];

    [GeneratedRegex(@"\S+@\S+\.\S+|https?://|www\.|(?:\d[\s\-]?){7,}", RegexOptions.IgnoreCase)]
    private static partial Regex Contact();
}
