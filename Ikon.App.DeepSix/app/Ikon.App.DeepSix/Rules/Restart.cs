/// <summary>
/// Who may begin a boat's dive again while it is still going on: the person who began it, or everybody on board together, by a vote on their own pages.
/// A dive that is over, or that began by itself, anybody may begin again.
/// </summary>
public sealed class Restart
{
    /// <summary>A vote is open for this many seconds.</summary>
    public const double VoteSeconds = 20;

    public enum Outcome
    {
        /// <summary>Nothing changes.</summary>
        None,

        /// <summary>The dive begins again now.</summary>
        Begin,

        /// <summary>The others are asked.</summary>
        Vote,

        /// <summary>Somebody said no, so the dive goes on.</summary>
        Refused,
    }

    /// <param name="By">The user who asked.</param>
    /// <param name="Agreed">The users who have said yes, with the one who asked.</param>
    public sealed record Asking(Mission Mission, string By, DateTimeOffset Until, IReadOnlySet<string> Agreed);

    /// <summary>The user who began this dive, or null when it began by itself.</summary>
    public string? Starter { get; private set; }

    /// <summary>The vote that is open, if any.</summary>
    public Asking? Asked { get; private set; }

    /// <summary>A dive has begun. A vote about the last one is over with it.</summary>
    public void Began(string? starter) => (Starter, Asked) = (starter, null);

    /// <summary>Somebody wants to begin again with a mission.</summary>
    /// <param name="aboard">The users who stand at this boat's pages now, without the big screens.</param>
    /// <param name="isOver">Whether the dive has ended.</param>
    public Outcome Ask(string userId, Mission mission, IReadOnlyCollection<string> aboard, bool isOver, DateTimeOffset now)
    {
        if (isOver || Starter == null || userId == Starter || aboard.All(u => u == userId))
        {
            Asked = null;
            return Outcome.Begin;
        }

        // One vote at a time. Whoever asks while one is open has said yes to it
        if (Asked is { } open && now < open.Until)
        {
            return Answer(userId, isYes: true, aboard, now);
        }

        Asked = new Asking(mission, userId, now + TimeSpan.FromSeconds(VoteSeconds), new HashSet<string> { userId });
        return Outcome.Vote;
    }

    /// <summary>Somebody answers the vote that is open.</summary>
    public Outcome Answer(string userId, bool isYes, IReadOnlyCollection<string> aboard, DateTimeOffset now)
    {
        if (Asked is not { } open || now >= open.Until || !aboard.Contains(userId))
        {
            return Outcome.None;
        }

        if (!isYes)
        {
            Asked = null;
            return Outcome.Refused;
        }

        Asked = open with { Agreed = new HashSet<string>(open.Agreed) { userId } };
        return Settle(aboard, now);
    }

    /// <summary>Looks at the vote again, after time has passed or somebody has left.</summary>
    /// <returns>Begin when everybody who is still on board has agreed, Refused when the time is up, None otherwise.</returns>
    public Outcome Settle(IReadOnlyCollection<string> aboard, DateTimeOffset now)
    {
        if (Asked is not { } open)
        {
            return Outcome.None;
        }

        if (now >= open.Until)
        {
            Asked = null;
            return Outcome.Refused;
        }

        // The one who asked may be a big screen, which is not on board. Only the people at the other pages have to agree
        return aboard.All(open.Agreed.Contains) ? Outcome.Begin : Outcome.None;
    }
}
