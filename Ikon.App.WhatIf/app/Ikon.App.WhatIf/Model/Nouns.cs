/// <summary>The words that a business has for its own things. An AI picks them, and they stand inside sentences and labels, so only plain English nouns pass.</summary>
public static partial class Nouns
{
    public const string AnySession = "session";
    public const string AnyStart = "what it took to get started";

    [GeneratedRegex("^[a-z]{3,14}$")]
    private static partial Regex OneWord();

    [GeneratedRegex("^(the )?[a-z]+(?:[ -][a-z]+){0,3}$")]
    private static partial Regex FewWords();

    /// <summary>What people come for at a set time: a cruise, a class, a tour.</summary>
    public static string Session(string? word) => word?.Trim().ToLowerInvariant() is { } one && OneWord().IsMatch(one) ? one : AnySession;

    /// <summary>What most of the money at the start went to, such as "the boat". Empty when nobody can say.</summary>
    public static string Start(string? words) => words?.Trim().ToLowerInvariant() is { Length: > 2 and <= 30 } few && FewWords().IsMatch(few) ? few.StartsWith("the ", StringComparison.Ordinal) ? few : $"the {few}" : "";

    public static string Many(string word) =>
        word.EndsWith('s') || word.EndsWith('x') || word.EndsWith('z') || word.EndsWith("ch", StringComparison.Ordinal) || word.EndsWith("sh", StringComparison.Ordinal) ? $"{word}es"
        : word.EndsWith('y') && word.Length > 1 && !"aeiou".Contains(word[^2]) ? $"{word[..^1]}ies"
        : $"{word}s";
}
