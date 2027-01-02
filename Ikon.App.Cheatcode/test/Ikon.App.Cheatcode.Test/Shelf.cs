/// <summary>A store in memory that keeps what the app's tables keep.</summary>
public sealed class Shelf : IStore
{
    private sealed record Link(string Key, string UserId, string Print, IReadOnlyList<Cheat> Cheats, DateTimeOffset Used);

    private readonly Dictionary<string, (IReadOnlyList<Cheat> Cheats, DateTimeOffset Used)> _worlds = [];
    private readonly List<Link> _links = [];
    private readonly Dictionary<(string, DateOnly, Use), int> _counts = [];
    private readonly Dictionary<string, DateTimeOffset> _cleared = [];
    private readonly Dictionary<string, DateTimeOffset> _unlinked = [];

    /// <summary>How many deletions and stops are remembered.</summary>
    public int Marks => _cleared.Count + _unlinked.Count;

    /// <summary>What the last clean-up was asked to delete.</summary>
    public (DateTimeOffset Since, DateOnly Today, DateTimeOffset MarksSince)? Taken { get; private set; }

    public int Links => _links.Count;

    /// <summary>Every key that somebody tried to open.</summary>
    public List<string> Tried { get; } = [];

    /// <summary>Runs in the middle of every write of a world, where the database would be busy.</summary>
    public Func<Task> WhileSaving { get; set; } = () => Task.CompletedTask;

    public Task<IReadOnlyList<Cheat>?> WorldAsync(string userId, DateTimeOffset at)
    {
        if (!_worlds.TryGetValue(userId, out var world))
        {
            return Task.FromResult<IReadOnlyList<Cheat>?>(null);
        }

        _worlds[userId] = (world.Cheats, at);
        return Task.FromResult<IReadOnlyList<Cheat>?>(world.Cheats);
    }

    public async Task<bool> SaveWorldAsync(string userId, IReadOnlyList<Cheat> cheats, DateTimeOffset begun, DateTimeOffset at)
    {
        await WhileSaving();

        if (_cleared.TryGetValue(userId, out var cleared) && cleared >= begun)
        {
            return false;
        }

        _worlds[userId] = (cheats, at);
        return true;
    }

    public Task ClearAsync(string userId, DateTimeOffset at)
    {
        _cleared[userId] = at;
        _links.RemoveAll(l => l.UserId == userId);
        _worlds.Remove(userId);
        return Task.CompletedTask;
    }

    public Task<string?> LinkOfAsync(string userId, string print) => Task.FromResult(_links.FirstOrDefault(l => l.UserId == userId && l.Print == print)?.Key);

    public Task<string?> LinkAsync(string key, string userId, string print, IReadOnlyList<Cheat> shared, DateTimeOffset begun, DateTimeOffset at)
    {
        if ((_cleared.TryGetValue(userId, out var cleared) && cleared >= begun) || (_unlinked.TryGetValue(userId, out var unlinked) && unlinked >= begun))
        {
            return Task.FromResult<string?>(null);
        }

        if (_links.FirstOrDefault(l => l.UserId == userId && l.Print == print) is { } known)
        {
            return Task.FromResult<string?>(known.Key);
        }

        _links.Add(new Link(key, userId, print, shared, at));
        return Task.FromResult<string?>(key);
    }

    public Task<IReadOnlyList<Cheat>?> VisitAsync(string key, DateTimeOffset at)
    {
        Tried.Add(key);
        var i = _links.FindIndex(l => l.Key == key);

        if (i < 0)
        {
            return Task.FromResult<IReadOnlyList<Cheat>?>(null);
        }

        _links[i] = _links[i] with { Used = at };
        return Task.FromResult<IReadOnlyList<Cheat>?>(_links[i].Cheats);
    }

    public Task<bool> HasLinksAsync(string userId) => Task.FromResult(_links.Any(l => l.UserId == userId));

    public Task<int> UnlinkAsync(string userId, DateTimeOffset at)
    {
        _unlinked[userId] = at;
        return Task.FromResult(_links.RemoveAll(l => l.UserId == userId));
    }

    public Task<int> CountAsync(string userId, DateOnly day, Use use) => Task.FromResult(_counts[(userId, day, use)] = _counts.GetValueOrDefault((userId, day, use)) + 1);

    public Task<int> CountedAsync(string userId, DateOnly day, Use use) => Task.FromResult(_counts.GetValueOrDefault((userId, day, use)));

    public Task<(int Worlds, int Links)> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
    {
        Taken = (since, today, marksSince);

        foreach (var marks in new[] { _cleared, _unlinked })
        {
            foreach (var userId in marks.Where(m => m.Value < marksSince).Select(m => m.Key).ToList())
            {
                marks.Remove(userId);
            }
        }

        var links = _links.RemoveAll(l => l.Used < since);
        var old = _worlds.Where(w => w.Value.Used < since).Select(w => w.Key).ToList();
        old.ForEach(userId => _worlds.Remove(userId));

        foreach (var key in _counts.Keys.Where(k => k.Item2 < today).ToList())
        {
            _counts.Remove(key);
        }

        return Task.FromResult((old.Count, links));
    }
}

/// <summary>A reader that says what the test tells it to, and remembers what it was shown.</summary>
public sealed class Reader : IChecker
{
    public bool Fine { get; set; } = true;

    public bool IsDown { get; set; }

    public List<IReadOnlyList<Cheat>> Read { get; } = [];

    public Task<bool> IsFineAsync(IReadOnlyList<Cheat> cheats)
    {
        Read.Add(cheats);
        return IsDown ? throw new TimeoutException() : Task.FromResult(Fine);
    }
}

public sealed class Clock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;
}
