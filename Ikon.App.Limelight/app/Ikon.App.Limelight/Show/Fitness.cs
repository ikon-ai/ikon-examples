/// <summary>What may be put on a big screen and said aloud in front of a room of friends or colleagues.</summary>
public static class Fitness
{
    /// <param name="scores">What a moderation model found, 0 to 1 for each kind.</param>
    /// <returns>
    /// True when every kind is under its limit and false when one is not. Null when the answer can't be judged, because it names no kind or has a
    /// score that is no number: that text was not checked, which is never a pass.
    /// </returns>
    public static bool? IsFit(IEnumerable<(string Kind, double Score)> scores)
    {
        var found = scores.ToList();

        if (found.Count == 0 || found.Any(s => !double.IsFinite(s.Score) || s.Score < 0))
        {
            return null;
        }

        return found.All(s => s.Score < Limit(s.Kind));
    }

    /// <summary>Two checks of the same text. It is fit only when both say so, and unfit as soon as one says so.</summary>
    /// <returns>Null when nobody found it unfit and one of the checks could not run.</returns>
    public static bool? Both(bool? one, bool? other) => one == false || other == false ? false : one == true && other == true ? true : null;

    // Quizzes are full of battles, heists and poisons, and a host teases, so the limits for violence and harassment are higher
    private static double Limit(string kind) =>
        kind.StartsWith("sexual", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("hate", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("self", StringComparison.OrdinalIgnoreCase) ? 0.25 :
        kind.StartsWith("harassment", StringComparison.OrdinalIgnoreCase) ? 0.4 : 0.7;
}
