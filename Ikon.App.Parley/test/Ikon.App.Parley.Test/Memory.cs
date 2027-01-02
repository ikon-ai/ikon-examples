/// <summary>A store in memory that counts as <see cref="Allowance.After"/> says, which the database does in one statement.</summary>
internal sealed class Memory : IStore
{
    public Dictionary<string, (Me Me, DateTimeOffset Until)> Kept { get; } = [];

    public Dictionary<string, DateTimeOffset> Forgotten { get; } = [];

    public Dictionary<(string UserId, DateOnly Day, Costly What), int> Used { get; } = [];

    /// <summary>Runs after something is kept and before the caller goes on, as a deletion at another table would.</summary>
    public Func<Task>? AfterKeep { get; set; }

    /// <summary>What the clean-up was last asked to delete.</summary>
    public (DateTimeOffset Since, DateOnly Today, DateTimeOffset MarksSince)? Unused { get; private set; }

    public Task<Me?> KeptAsync(string userId) => Task.FromResult(Kept.TryGetValue(userId, out var kept) ? kept.Me : null);

    public async Task KeepAsync(string userId, Me me, DateTimeOffset until)
    {
        Kept[userId] = (me, until);

        if (AfterKeep is { } then)
        {
            AfterKeep = null;
            await then();
        }
    }

    public Task ClearAsync(string userId)
    {
        Kept.Remove(userId);
        return Task.CompletedTask;
    }

    public Task MarkForgottenAsync(string userId, DateTimeOffset at)
    {
        Forgotten[userId] = at;
        return Task.CompletedTask;
    }

    public Task<DateTimeOffset?> ForgottenAtAsync(string userId) => Task.FromResult(Forgotten.TryGetValue(userId, out var at) ? at : (DateTimeOffset?)null);

    public Task<bool> TakeAsync(string userId, DateOnly day, Costly what, int amount, int most)
    {
        var used = Used.GetValueOrDefault((userId, day, what));

        if (amount < 0 || used + amount > most)
        {
            return Task.FromResult(false);
        }

        Used[(userId, day, what)] = used + amount;
        return Task.FromResult(true);
    }

    public Task<int> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
    {
        Unused = (since, today, marksSince);
        return Task.FromResult(0);
    }
}
