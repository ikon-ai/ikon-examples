/// <summary>Keeps each person's line, counts their requests to the engineer, and deletes what is kept.</summary>
public sealed class Keeper(IStore store, TimeProvider clock)
{
    /// <summary>How long a line stays when the person doesn't come.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>How long it is remembered that a person deleted their data. The engineer works for some minutes, so a day covers whatever was under way.</summary>
    public static readonly TimeSpan MarkLifetime = TimeSpan.FromDays(1);

    public DateTimeOffset Now => clock.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(Now.UtcDateTime);

    /// <summary>Reads what is kept of a person who has just come. The visit keeps it for another <see cref="Lifetime"/>.</summary>
    /// <returns>Null when nothing is kept of them.</returns>
    public async Task<Plan?> ArriveAsync(string userId)
    {
        await store.UseAsync(userId, Now);
        return await store.KeptAsync(userId);
    }

    /// <summary>Counts a request to the engineer, before the engineer starts.</summary>
    /// <returns>How many more the person has today, or null when this one is over the day's limit.</returns>
    public async Task<int?> AskAsync(string userId)
    {
        var left = Allowance.RequestsPerDay - await store.CountAsync(userId, Today);
        return left < 0 ? null : left;
    }

    public async Task<bool> IsEnoughAsync(string userId) => await store.CountedAsync(userId, Today) >= Allowance.RequestsPerDay;

    /// <param name="begun">
    /// When the person did what led to this. What was begun before they deleted their data is not kept, wherever the deletion ran: an account is
    /// deleted in another instance than the one whose engineer is still working.
    /// </param>
    /// <returns>Whether it is kept now.</returns>
    public async Task<bool> KeepAsync(string userId, Plan plan, DateTimeOffset begun)
    {
        await store.KeepAsync(userId, plan, Now);

        // Read only now that it is written. A deletion marks first and deletes after, so one that ran meanwhile has left its mark or taken the row
        if (await store.ClearedAtAsync(userId) is { } cleared && cleared >= begun)
        {
            await store.ClearAsync(userId);
            return false;
        }

        return true;
    }

    /// <summary>Deletes the line of one person. Their requests of today stay counted, or deleting would lift the limit.</summary>
    public async Task ForgetAsync(string userId)
    {
        await store.MarkClearedAsync(userId, Now);
        await store.ClearAsync(userId);
    }

    /// <returns>How many people's lines were deleted.</returns>
    public Task<int> ForgetUnusedAsync() => store.TakeUnusedAsync(Now - Lifetime, Today, Now - MarkLifetime);
}
