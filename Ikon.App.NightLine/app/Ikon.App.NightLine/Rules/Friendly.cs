/// <summary>What a safety check made of some words.</summary>
public enum Verdict
{
    Fine,
    Refused,

    /// <summary>The words sound like somebody who may hurt themselves. They don't go out, and the person is told where real help is.</summary>
    Heavy,

    /// <summary>The words could lead somebody to a person: contact details, a link, or the name of a real private person.</summary>
    Reachable,

    /// <summary>The check did not run, or said nothing. What nobody checked goes nowhere.</summary>
    NotChecked,
}

/// <summary>What a language model fills in when it reads a caller's words for anything that could lead somebody to a person.</summary>
public sealed class ReachDraft
{
    /// <summary>True until the model says otherwise, so an answer that leaves it out lets nothing through.</summary>
    public bool CouldReachSomebody { get; set; } = true;
}

/// <summary>What may go out to everybody who listens.</summary>
public static class Friendly
{
    private const double Limit = 0.35;

    /// <param name="read">What the model answered, or null when it could not be asked.</param>
    public static Verdict Reach(ReachDraft? read) => read == null ? Verdict.NotChecked : read.CouldReachSomebody ? Verdict.Reachable : Verdict.Fine;

    /// <param name="scores">What a moderation model found, from 0 to 1, or null when it could not be asked. An answer without any score is no check, and neither is a score that is no number.</param>
    public static Verdict Judge(IEnumerable<(string Category, double Score)>? scores)
    {
        var found = scores?.ToList();

        if (found == null || found.Count == 0 || found.Any(s => double.IsNaN(s.Score)))
        {
            return Verdict.NotChecked;
        }

        if (found.Any(s => s.Category.StartsWith("self-harm", StringComparison.OrdinalIgnoreCase) && s.Score >= Limit))
        {
            return Verdict.Heavy;
        }

        return found.All(s => s.Score < Limit) ? Verdict.Fine : Verdict.Refused;
    }
}
