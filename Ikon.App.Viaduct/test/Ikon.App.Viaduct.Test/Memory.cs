/// <summary>
/// A store in memory that keeps what the app's tables keep, and decides as little as they do. The app's SQL (ViaductApp.Store.cs) is not covered by
/// any test, so a rule belongs in <see cref="Keeper"/> and not there.
/// </summary>
public sealed class Memory : IStore
{
    private readonly Dictionary<string, (Plan Plan, DateTimeOffset Used)> _kept = [];
    private readonly Dictionary<(string, DateOnly), int> _counts = [];
    private readonly Dictionary<string, DateTimeOffset> _cleared = [];

    public int Counts => _counts.Count;

    public int Marks => _cleared.Count;

    /// <summary>Awaited by a save after it wrote, so that a test can let something else happen in between.</summary>
    public Func<Task>? AfterKeeping { get; set; }

    public Task<Plan?> KeptAsync(string userId) => Task.FromResult(_kept.TryGetValue(userId, out var row) ? row.Plan : null);

    public async Task KeepAsync(string userId, Plan plan, DateTimeOffset at)
    {
        _kept[userId] = (plan, at);

        if (AfterKeeping is { } meanwhile)
        {
            AfterKeeping = null;
            await meanwhile();
        }
    }

    public Task UseAsync(string userId, DateTimeOffset at)
    {
        if (_kept.TryGetValue(userId, out var row))
        {
            _kept[userId] = (row.Plan, at);
        }

        return Task.CompletedTask;
    }

    public Task ClearAsync(string userId)
    {
        _kept.Remove(userId);
        return Task.CompletedTask;
    }

    public Task MarkClearedAsync(string userId, DateTimeOffset at)
    {
        _cleared[userId] = at;
        return Task.CompletedTask;
    }

    public Task<DateTimeOffset?> ClearedAtAsync(string userId) => Task.FromResult<DateTimeOffset?>(_cleared.TryGetValue(userId, out var at) ? at : null);

    public Task<int> CountAsync(string userId, DateOnly day) => Task.FromResult(_counts[(userId, day)] = _counts.GetValueOrDefault((userId, day)) + 1);

    public Task<int> CountedAsync(string userId, DateOnly day) => Task.FromResult(_counts.GetValueOrDefault((userId, day)));

    public Task<int> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
    {
        var unused = _kept.Where(k => k.Value.Used < since).Select(k => k.Key).ToList();
        unused.ForEach(userId => _kept.Remove(userId));
        _counts.Keys.Where(k => k.Item2 < today).ToList().ForEach(k => _counts.Remove(k));
        _cleared.Where(c => c.Value < marksSince).Select(c => c.Key).ToList().ForEach(userId => _cleared.Remove(userId));
        return Task.FromResult(unused.Count);
    }
}

/// <summary>A clock that the test sets.</summary>
public sealed class Clock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;
}
