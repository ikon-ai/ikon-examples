/// <summary>What a safety model made of some words.</summary>
public enum Fit
{
    /// <summary>The model scored the words, and every score is low.</summary>
    Yes,

    /// <summary>The model scored the words, and a score is too high.</summary>
    No,

    /// <summary>There is no score, or one that is not a number: nobody has checked the words.</summary>
    NotChecked,
}

/// <summary>What may be put before another person: a report behind a link, and an approver's line.</summary>
public static class Friendly
{
    private const double Limit = 0.35;

    /// <param name="scores">What a moderation model found, from 0 to 1.</param>
    public static Fit Judge(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count == 0 || found.Any(s => double.IsNaN(s.Score)) ? Fit.NotChecked : found.All(s => s.Score < Limit) ? Fit.Yes : Fit.No;
    }
}
