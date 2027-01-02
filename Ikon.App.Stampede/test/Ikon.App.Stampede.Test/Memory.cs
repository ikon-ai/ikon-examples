/// <summary>A store in memory. Its statements are whole steps, as the database's are.</summary>
internal sealed class Memory : IStore
{
    public Dictionary<string, DateTimeOffset> Forgotten { get; } = [];

    public Dictionary<(string UserId, DateOnly Day, Costly What), int> Used { get; } = [];

    public Task<int> CountAsync(string userId, DateOnly day, Costly what) => Task.FromResult(Used[(userId, day, what)] = Used.GetValueOrDefault((userId, day, what)) + 1);

    public Task MarkForgottenAsync(string userId, DateTimeOffset at)
    {
        Forgotten[userId] = at;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<string, DateTimeOffset>> ForgottenAtAsync(IReadOnlyCollection<string> userIds) =>
        Task.FromResult<IReadOnlyDictionary<string, DateTimeOffset>>(Forgotten.Where(f => userIds.Contains(f.Key)).ToDictionary());

    public Task<int> TakeOldAsync(DateOnly today, DateTimeOffset marksSince)
    {
        var counts = Used.Keys.Where(k => k.Day < today).ToList();
        var marks = Forgotten.Where(f => f.Value < marksSince).Select(f => f.Key).ToList();
        counts.ForEach(k => Used.Remove(k));
        marks.ForEach(k => Forgotten.Remove(k));
        return Task.FromResult(counts.Count + marks.Count);
    }
}

/// <summary>A clock that the test moves.</summary>
internal sealed class Clock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    /// <summary>Every wait for a time is over at once.</summary>
    public bool IsImpatient { get; init; }

    public override DateTimeOffset GetUtcNow() => Now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (!IsImpatient)
        {
            return base.CreateTimer(callback, state, dueTime, period);
        }

        callback(state);
        return new Rung();
    }

    private sealed class Rung : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => false;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
