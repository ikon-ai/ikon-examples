/// <summary>How far the page is with loading what is stored for it.</summary>
public enum Reach
{
    Looking,

    /// <summary>It was read, or it is sure that there is nothing.</summary>
    Known,
    Away,
}

public enum Showing
{
    Sample,
    Errand,
    Replay,
}

/// <summary>Decides what somebody sees who opens the page. Something is always shown, however slow or broken the storage is.</summary>
public static class Arrival
{
    public const string Unreachable = "This errand can't be reached right now.";

    /// <summary>What to show now, and whether to say that something couldn't be reached.</summary>
    /// <param name="replay">How far a shared replay is, or null when the link has none.</param>
    public static (Showing Shows, bool IsAway) For(Reach room, bool hasErrand, Reach? replay, bool hasReplay) =>
        (hasReplay ? Showing.Replay : hasErrand ? Showing.Errand : Showing.Sample, !hasReplay && (replay ?? (hasErrand ? Reach.Known : room)) == Reach.Away);

    /// <summary>Reads something that is kept, but waits only so long for it.</summary>
    public static async Task<(Reach Reach, T? Found, Exception? Problem)> FetchAsync<T>(Func<Task<T?>> read, TimeProvider clock) where T : class
    {
        try
        {
            return (Reach.Known, await Task.Run(read).WaitAsync(TimeSpan.FromMilliseconds(Limits.ReachFor), clock), null);
        }
        catch (Exception e)
        {
            return (Reach.Away, null, e);
        }
    }
}
