/// <summary>Keeps the name each person last played under, counts what costs money, and forgets.</summary>
public sealed class Keeper(IStore store, TimeProvider clock)
{
    /// <summary>How long a name stays when the person doesn't come.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>How long it is remembered that a person deleted their data. A show lasts some minutes, so a day covers whatever was under way.</summary>
    public static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(1);

    public DateTimeOffset Now => clock.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);

    /// <summary>The name of somebody who has come, which keeps it for another <see cref="Lifetime"/>. It passed the check before it was kept.</summary>
    /// <returns>Nothing when no name is kept of them.</returns>
    public async Task<string> ArriveAsync(string userId) => await store.UseNameAsync(userId, Now) ?? "";

    /// <param name="begun">
    /// When the person did what led to this. A name that was being checked when they deleted their data is not kept, in whichever room or on
    /// whichever page the deletion ran.
    /// </param>
    /// <returns>Whether it is kept now.</returns>
    public async Task<bool> KeepNameAsync(string userId, string name, DateTimeOffset begun)
    {
        await store.KeepNameAsync(userId, name, begun, Now);

        // Read once more now that it is written. A deletion marks first and deletes after, so one that ran at the same moment has left its mark or taken the row
        if (await WasForgottenSinceAsync(userId, begun))
        {
            await store.ClearAsync(userId);
            return false;
        }

        return true;
    }

    /// <returns>Whether the person has deleted their data anywhere since <paramref name="since"/>.</returns>
    public async Task<bool> WasForgottenSinceAsync(string userId, DateTimeOffset since) => await store.ForgottenAtAsync(userId) is { } at && at >= since;

    /// <summary>Deletes the name of one person. What they used today stays counted, or deleting would give them a new day.</summary>
    public async Task ForgetAsync(string userId)
    {
        await store.MarkForgottenAsync(userId, Now);
        await store.ClearAsync(userId);
    }

    /// <summary>Counts one more of what costs money, before it is used.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    public async Task<string?> WhyNotAsync(string userId, Costly what) => Allowance.WhyNot(what, await store.CountAsync(userId, Today, what));

    /// <returns>Whether the person has had all of today's.</returns>
    public async Task<bool> IsSpentAsync(string userId, Costly what) => await store.CountedAsync(userId, Today, what) >= Allowance.Most(what);

    /// <returns>How many people's names were deleted.</returns>
    public Task<int> ForgetUnusedAsync() => store.TakeUnusedAsync(Now - Lifetime, Today, Now - MarkLifetime);
}
