/// <summary>
/// How much one person may ask of the painter in a day. Every try is a call to a language model, so tries are counted
/// and not paintings: a painting that fails twice has cost three.
/// </summary>
public static class Allowance
{
    public const int MostTries = 20;

    /// <summary>The most characters of one wish that reach the painter. The page's field has the same limit, but a page can be made to send more.</summary>
    public const int LongestWords = 300;

    /// <summary>What a person typed, as the painter gets it: without the space around it and no longer than <see cref="LongestWords"/>.</summary>
    public static string Cut(string words)
    {
        words = words.Trim();
        return words.Length > LongestWords ? words[..LongestWords] : words;
    }

    /// <param name="used">How many tries the person has used today (UTC), this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(int used) => used <= MostTries ? null : "The painter has put the brushes away for today. Come back tomorrow, and move things about until then.";
}
