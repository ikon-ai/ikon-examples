/// <summary>The mountain people are on, and one that was finished while somebody rode. Nobody loses the slope under their board, so that one waits and is offered when the ride is over.</summary>
/// <param name="Waiting">A mountain from a wish, which is paid for and can be opened when nobody rides.</param>
public sealed record MountainChoice(Mountain Now, Mountain? Waiting = null)
{
    /// <param name="mayWait">The mountain took a while to make, so it waits for the end of a ride. A mountain that somebody picks from the list doesn't.</param>
    public MountainChoice Switch(Mountain to, bool isRiding, bool mayWait) => !isRiding ? new MountainChoice(to) : mayWait ? this with { Waiting = to } : this;
}
