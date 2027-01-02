/// <summary>Where each person's trip and changes and the day's counts are kept. It decides nothing: the rules are in <see cref="Keeper"/>.</summary>
public interface IStore
{
    /// <returns>What is kept of the person, or null when nothing is.</returns>
    Task<Kept?> KeptAsync(string userId);

    Task KeepAsync(string userId, Kept kept, DateTimeOffset at);

    /// <summary>Marks what is kept of a person as used now.</summary>
    Task UseAsync(string userId, DateTimeOffset at);

    /// <summary>Deletes what is kept of a person. The day's counts stay.</summary>
    Task ClearAsync(string userId);

    /// <summary>Remembers when a person deleted their data, where every instance of the app reads it.</summary>
    Task MarkClearedAsync(string userId, DateTimeOffset at);

    /// <returns>When the person last deleted their data, or null.</returns>
    Task<DateTimeOffset?> ClearedAtAsync(string userId);

    /// <summary>Counts one more question, in one step with reading the count.</summary>
    /// <returns>The count of that day with this one.</returns>
    Task<int> CountAsync(string userId, DateOnly day);

    Task<int> CountedAsync(string userId, DateOnly day);

    /// <summary>
    /// Deletes what nobody used since <paramref name="since"/>, counts of days before <paramref name="today"/> and marks of deletions before
    /// <paramref name="marksSince"/>.
    /// </summary>
    /// <returns>How many people's trips and changes.</returns>
    Task<int> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince);
}
