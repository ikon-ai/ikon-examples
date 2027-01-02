/// <summary>Keeps how each person sat down last time, counts their day, and forgets.</summary>
public sealed class Keeper(IStore store, TimeProvider clock)
{
    /// <summary>How long a name, language and voice stay after the person's last visit.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>How long it is remembered that a person deleted their data. A table is open for an evening, so a day covers what was under way.</summary>
    public static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(1);

    public DateTimeOffset Now => clock.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);

    /// <summary>What is kept of somebody who has come to a table, which keeps it for another <see cref="Lifetime"/>.</summary>
    /// <returns>Null when nothing is kept of them.</returns>
    public async Task<Me?> ArriveAsync(string userId)
    {
        var begun = Now;
        return await store.KeptAsync(userId) is { } me && await KeepAsync(userId, me, begun) ? me : null;
    }

    /// <returns>What is kept of a person, or null. Reading it keeps it no longer.</returns>
    public Task<Me?> KeptAsync(string userId) => store.KeptAsync(userId);

    /// <summary>Whether a name has to be checked before the person sits down with it. Only a name that they sit with, or one that was kept after a check, has passed.</summary>
    /// <param name="seated">The name the person sits with now, or null.</param>
    /// <param name="kept">What is kept of the person, or null.</param>
    public static bool NeedsCheck(string name, string? seated, Me? kept) => name != seated && !(kept is { IsChecked: true } && kept.Name == name);

    /// <summary>Counts something that costs against the person's day, before it is done.</summary>
    /// <returns>False when the day has no room for it. Nothing is counted then.</returns>
    public Task<bool> TakeAsync(string userId, Costly what, int amount = 1) => store.TakeAsync(userId, Today, what, amount, Allowance.Most(what));

    /// <param name="begun">
    /// When the person did what led to this. What was begun before they deleted their data is not kept, at whichever table the deletion ran.
    /// </param>
    /// <returns>Whether it is kept now.</returns>
    public async Task<bool> KeepAsync(string userId, Me me, DateTimeOffset begun)
    {
        await store.KeepAsync(userId, me, Now + Lifetime);

        // Read only now that it is written. A deletion marks first and deletes after, so one that ran meanwhile has left its mark or taken the file
        if (await WasForgottenSinceAsync(userId, begun))
        {
            await store.ClearAsync(userId);
            return false;
        }

        return true;
    }

    /// <returns>Whether the person has deleted their data at any table since <paramref name="since"/>.</returns>
    public async Task<bool> WasForgottenSinceAsync(string userId, DateTimeOffset since) => await store.ForgottenAtAsync(userId) is { } at && at >= since;

    /// <summary>Deletes what is kept of one person. What they used today stays counted, or deleting would lift the limit.</summary>
    public async Task ForgetAsync(string userId)
    {
        await store.MarkForgottenAsync(userId, Now);
        await store.ClearAsync(userId);
    }

    /// <returns>How many people's old names were deleted.</returns>
    public Task<int> ForgetUnusedAsync() => store.TakeUnusedAsync(Now - Lifetime, Today, Now - MarkLifetime);
}
