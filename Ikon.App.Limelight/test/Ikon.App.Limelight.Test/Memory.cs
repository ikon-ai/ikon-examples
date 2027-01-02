/// <summary>A store in memory. Its statements are whole steps, as the database's are.</summary>
internal sealed class Memory : IStore
{
    public Dictionary<string, (string Name, DateTimeOffset SeenAt)> Names { get; } = [];

    public Dictionary<string, DateTimeOffset> Forgotten { get; } = [];

    public Dictionary<(string UserId, DateOnly Day, Costly What), int> Used { get; } = [];

    /// <summary>Runs after a name is kept and before the caller goes on, as a deletion in another room would.</summary>
    public Func<Task>? AfterKeep { get; set; }

    /// <summary>What the clean-up was last asked to delete.</summary>
    public (DateTimeOffset Since, DateOnly Today, DateTimeOffset MarksSince)? Unused { get; private set; }

    public Task<string?> UseNameAsync(string userId, DateTimeOffset at)
    {
        if (!Names.TryGetValue(userId, out var kept))
        {
            return Task.FromResult<string?>(null);
        }

        Names[userId] = (kept.Name, at);
        return Task.FromResult<string?>(kept.Name);
    }

    public async Task KeepNameAsync(string userId, string name, DateTimeOffset begun, DateTimeOffset at)
    {
        if (!(Forgotten.TryGetValue(userId, out var forgotten) && forgotten >= begun))
        {
            Names[userId] = (name, at);
        }

        if (AfterKeep is { } then)
        {
            AfterKeep = null;
            await then();
        }
    }

    public Task ClearAsync(string userId)
    {
        Names.Remove(userId);
        return Task.CompletedTask;
    }

    public Task MarkForgottenAsync(string userId, DateTimeOffset at)
    {
        Forgotten[userId] = at;
        return Task.CompletedTask;
    }

    public Task<DateTimeOffset?> ForgottenAtAsync(string userId) => Task.FromResult(Forgotten.TryGetValue(userId, out var at) ? at : (DateTimeOffset?)null);

    public Task<int> CountAsync(string userId, DateOnly day, Costly what) => Task.FromResult(Used[(userId, day, what)] = Used.GetValueOrDefault((userId, day, what)) + 1);

    public Task<int> CountedAsync(string userId, DateOnly day, Costly what) => Task.FromResult(Used.GetValueOrDefault((userId, day, what)));

    public Task<int> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
    {
        Unused = (since, today, marksSince);
        return Task.FromResult(0);
    }
}
