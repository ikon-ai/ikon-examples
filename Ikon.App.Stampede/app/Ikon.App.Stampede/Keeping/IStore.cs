/// <summary>Where the day's counts and the marks of deletions are kept. It decides nothing: the rules are in <see cref="Keeper"/>.</summary>
public interface IStore
{
    /// <summary>Counts one more of what costs money, in one step with reading the count.</summary>
    /// <returns>The count of that day with this one.</returns>
    Task<int> CountAsync(string userId, DateOnly day, Costly what);

    /// <summary>Remembers when a person deleted their data, where every room reads it.</summary>
    Task MarkForgottenAsync(string userId, DateTimeOffset at);

    /// <returns>When each of these people last deleted their data. Somebody who never did is not in it.</returns>
    Task<IReadOnlyDictionary<string, DateTimeOffset>> ForgottenAtAsync(IReadOnlyCollection<string> userIds);

    /// <summary>Deletes the counts of days before <paramref name="today"/> and the marks of deletions before <paramref name="marksSince"/>.</summary>
    /// <returns>How many rows went.</returns>
    Task<int> TakeOldAsync(DateOnly today, DateTimeOffset marksSince);
}
