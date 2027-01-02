/// <summary>The changes of one request, each with the workshop before and after it.</summary>
/// <param name="Left">The workshop that Start over left, which Undo brings back whole.</param>
public sealed record Changes(Guid Request, ImmutableList<(Factory Before, Factory After)> Steps, Factory? Left = null)
{
    /// <summary>What can be undone after one more change: null when somebody else changed something in the middle of the request.</summary>
    public static Changes? Next(Changes? latest, Guid request, bool isFirst, Factory before, Factory after) =>
        isFirst ? new Changes(request, [(before, after)])
        : latest?.Request == request ? latest with { Steps = latest.Steps.Add((before, after)) }
        : null;
}
