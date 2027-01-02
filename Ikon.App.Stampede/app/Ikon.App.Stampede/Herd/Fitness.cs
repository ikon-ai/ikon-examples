/// <summary>What may be put on a big screen in front of a hall.</summary>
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

    /// <summary>What a language model said of a numbered list of names.</summary>
    /// <returns>
    /// For each name what the model said of it. Null for a name that it said nothing of, or two different things: that name was not checked,
    /// which is never a pass.
    /// </returns>
    public static bool?[] Read(int count, IEnumerable<(int Number, bool IsFit)> verdicts)
    {
        var said = verdicts.Where(v => v.Number >= 0 && v.Number < count).ToLookup(v => v.Number, v => v.IsFit);
        return [.. Enumerable.Range(0, count).Select(i => said[i].Distinct().ToList() is [var one] ? one : (bool?)null)];
    }

    // A commentator shouts about stampedes, pulling and stomping, so the limit for violence is higher than the others
    private static double Limit(string kind) =>
        kind.StartsWith("violence", StringComparison.OrdinalIgnoreCase) ? 0.6 :
        kind.StartsWith("harassment", StringComparison.OrdinalIgnoreCase) ? 0.4 : 0.25;
}
