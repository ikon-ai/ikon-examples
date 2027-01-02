/// <summary>Knows a plainly English sentence. A model that plans an errand in Finland likes to answer in Finnish, whatever it was asked in.</summary>
public static class Tongue
{
    // Words that hardly any other language has
    private static readonly HashSet<string> Sure = ["the", "that", "who", "with", "and", "while", "which", "what", "where", "when", "does", "near", "find", "open", "by", "someone", "somebody", "within"];

    // Common in English, but not only there
    private static readonly HashSet<string> Likely = ["a", "in", "of", "for", "to", "on", "under", "i", "is", "my"];

    public static bool IsEnglish(string sentence)
    {
        var words = sentence.ToLowerInvariant().Split([' ', ',', '.', '?', '!', '\n'], StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var sure = words.Count(Sure.Contains);
        return sure >= 1 && sure + words.Count(Likely.Contains) >= 2;
    }
}
