/// <summary>The track people are on, and one that was finished while they raced. A race is never taken away from under its cars, so that one opens when the race is over.</summary>
/// <param name="Next">Waits for the end of the race.</param>
public sealed record TrackChoice(Road Now, Road? Next = null)
{
    /// <param name="mayWait">The track took a while to make and is paid for, so it waits for the end of a race. A track that somebody picks from the list doesn't.</param>
    public TrackChoice Switch(Road to, bool isRacing, bool mayWait) => !isRacing ? new TrackChoice(to) : mayWait ? this with { Next = to } : this;

    /// <returns>The same choice when nothing waits or a race is on.</returns>
    public TrackChoice OpenNext(bool isRacing) => isRacing || Next == null ? this : new TrackChoice(Next);
}
