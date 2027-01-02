/// <summary>Where each person's name, the day's counts and the marks of deletions are kept. It decides nothing: the rules are in <see cref="Keeper"/>.</summary>
public interface IStore
{
    /// <summary>The name that is kept for a person, which this marks as used at <paramref name="at"/>.</summary>
    /// <returns>Null when none is kept.</returns>
    Task<string?> UseNameAsync(string userId, DateTimeOffset at);

    /// <summary>Keeps a name, unless the person has deleted their data since <paramref name="begun"/>. The same statement looks for the mark of the deletion and writes the name.</summary>
    Task KeepNameAsync(string userId, string name, DateTimeOffset begun, DateTimeOffset at);

    /// <summary>Deletes what is kept of a person. The day's counts stay.</summary>
    Task ClearAsync(string userId);

    /// <summary>Remembers when a person deleted their data, where every room reads it.</summary>
    Task MarkForgottenAsync(string userId, DateTimeOffset at);

    /// <returns>When the person last deleted their data, or null.</returns>
    Task<DateTimeOffset?> ForgottenAtAsync(string userId);

    /// <summary>Counts one more of what costs money, in one step with reading the count.</summary>
    /// <returns>The count of that day with this one.</returns>
    Task<int> CountAsync(string userId, DateOnly day, Costly what);

    Task<int> CountedAsync(string userId, DateOnly day, Costly what);

    /// <summary>
    /// Deletes the names that nobody used since <paramref name="since"/>, the counts of days before <paramref name="today"/> and the marks of
    /// deletions before <paramref name="marksSince"/>.
    /// </summary>
    /// <returns>How many people's names were deleted.</returns>
    Task<int> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince);
}
