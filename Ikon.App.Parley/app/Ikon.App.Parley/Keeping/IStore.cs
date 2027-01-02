/// <summary>Where a person's name, the day's counts and the marks of deletions are kept. It decides nothing: the rules are in <see cref="Keeper"/>.</summary>
public interface IStore
{
    /// <returns>How the person sat down last time, or null when nothing is kept of them.</returns>
    Task<Me?> KeptAsync(string userId);

    /// <param name="until">When it is deleted unless it is kept again.</param>
    Task KeepAsync(string userId, Me me, DateTimeOffset until);

    /// <summary>Deletes what is kept of a person. The day's counts stay.</summary>
    Task ClearAsync(string userId);

    /// <summary>Remembers when a person deleted their data, where every table reads it.</summary>
    Task MarkForgottenAsync(string userId, DateTimeOffset at);

    /// <returns>When the person last deleted their data, or null.</returns>
    Task<DateTimeOffset?> ForgottenAtAsync(string userId);

    /// <summary>Adds to a count of a person's day unless that takes it over <paramref name="most"/>, in one step with reading the count.</summary>
    /// <returns>False when it did not fit. Nothing is counted then.</returns>
    Task<bool> TakeAsync(string userId, DateOnly day, Costly what, int amount, int most);

    /// <summary>Deletes counts of days before <paramref name="today"/>, marks of deletions before <paramref name="marksSince"/> and what was kept in the old way and not written since <paramref name="since"/>.</summary>
    /// <returns>How many people's old names were deleted.</returns>
    Task<int> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince);
}
