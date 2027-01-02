/// <summary>Counts what costs money for each person and day, and remembers for a day who deleted their data. Nothing else about a person is kept: a herd lives in the memory of its room.</summary>
public sealed class Keeper(IStore store, TimeProvider clock)
{
    /// <summary>How long it is remembered that a person deleted their data. A name is checked within seconds, so a day covers whatever was under way.</summary>
    public static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(1);

    public DateTimeOffset Now => clock.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);

    /// <summary>How long a press waits for the count. A hall must not stand still because the database is slow.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    /// <summary>Counts one more of what costs money, before it is used.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    /// <exception cref="TimeoutException">The count took longer than <see cref="Patience"/>. It may still be counted.</exception>
    public async Task<string?> WhyNotAsync(string userId, Costly what) => Allowance.WhyNot(what, await store.CountAsync(userId, Today, what).WaitAsync(Patience, clock));

    /// <summary>Counts a name for its person and then for the room, so that somebody whose own names are used up can't use up the room's.</summary>
    /// <returns>Why the name is not checked today, or null.</returns>
    public async Task<string?> WhyNoNameAsync(string userId, RoomNames room)
    {
        if (room.IsSpent(Today))
        {
            return Allowance.RoomSpent;
        }

        return await WhyNotAsync(userId, Costly.Name) ?? (room.Count(Today) ? null : Allowance.RoomSpent);
    }

    /// <summary>Marks that a person deleted their data. What they used today stays counted, or deleting would give them a new day.</summary>
    public Task ForgetAsync(string userId) => store.MarkForgottenAsync(userId, Now);

    /// <param name="begun">For each person, when they did what is about to be shown.</param>
    /// <returns>The people who have deleted their data, in any room, since they began.</returns>
    public async Task<IReadOnlySet<string>> ForgottenSinceAsync(IReadOnlyDictionary<string, DateTimeOffset> begun)
    {
        var marks = await store.ForgottenAtAsync([.. begun.Keys]);
        return begun.Where(b => marks.TryGetValue(b.Key, out var at) && at >= b.Value).Select(b => b.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <returns>How many rows of days that are over went.</returns>
    public Task<int> CleanAsync() => store.TakeOldAsync(Today, Now - MarkLifetime);
}
