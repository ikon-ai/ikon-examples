/// <summary>What was found out about the lines of a song before they are sung. A pair has its number from 1, and the chorus has number 0.</summary>
public static class Verdict
{
    public const int Chorus = 0;

    /// <param name="fit">For each number, whether moderation found it fit for everybody. What is missing could not be checked.</param>
    /// <param name="judged">For each number, what the judge found wrong with it, or null. What is missing was not judged.</param>
    /// <returns>Why it isn't sung, or null.</returns>
    public static string? WhyNot(int number, IReadOnlyDictionary<int, bool> fit, IReadOnlyDictionary<int, string?> judged) =>
        !fit.TryGetValue(number, out var isFit) ? "It could not be checked"
        : !isFit ? "It isn't fit for everybody"
        : !judged.TryGetValue(number, out var wrong) ? "It could not be judged"
        : wrong;
}
