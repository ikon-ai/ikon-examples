/// <summary>A trial between two people that the court has kept.</summary>
/// <param name="WinnerId">The user id of who won. Empty for a puppet, and for somebody who has deleted their data.</param>
public sealed record Kept(string WinnerId, string LoserId);

/// <summary>The record between two friends: how often each has won against the other.</summary>
public static class Ledger
{
    /// <returns>The wins of the first and of the second in the trials that the two had against each other, whoever brought the case.</returns>
    public static (int First, int Second) Between(IEnumerable<Kept> trials, string first, string second)
    {
        if (first.Length == 0 || second.Length == 0 || first == second)
        {
            return (0, 0);
        }

        var theirs = trials.Where(t => (t.WinnerId == first && t.LoserId == second) || (t.WinnerId == second && t.LoserId == first)).ToList();
        return (theirs.Count(t => t.WinnerId == first), theirs.Count(t => t.WinnerId == second));
    }
}
