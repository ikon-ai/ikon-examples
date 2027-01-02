/// <summary>
/// A shelf in memory that keeps what the app's tables keep, and decides as little as they do. The app's SQL (GolemApp.Store.cs) is not covered by
/// any test, so a rule belongs in <see cref="Keeper"/> and not there.
/// </summary>
public sealed class Shelf : IStore
{
    private sealed record Kept(string UserId, Figure Figure, DateTimeOffset Used);

    private sealed record Link(string Key, string UserId, string FigureId, string Print, Figure Figure, DateTimeOffset Used);

    private readonly List<Kept> _figures = [];
    private readonly List<Link> _links = [];
    private readonly Dictionary<(string, DateOnly, Use), int> _counts = [];
    private readonly Dictionary<string, DateTimeOffset> _cleared = [];

    public int Links => _links.Count;

    /// <summary>Awaited by a save before it writes, so that a test can let something else happen in between.</summary>
    public Func<Task>? WhileChanging { get; set; }

    public Task<Figure?> FigureAsync(string userId, string figureId) => Task.FromResult(_figures.FirstOrDefault(k => k.UserId == userId && k.Figure.Id == figureId)?.Figure);

    public Task<bool> IsKeptAsync(string userId, string figureId) => Task.FromResult(_figures.Any(k => k.UserId == userId && k.Figure.Id == figureId));

    public Task MarkClearedAsync(string userId, DateTimeOffset at)
    {
        _cleared[userId] = at;
        return Task.CompletedTask;
    }

    public Task<DateTimeOffset?> ClearedAtAsync(string userId) => Task.FromResult<DateTimeOffset?>(_cleared.TryGetValue(userId, out var at) ? at : null);

    public Task<IReadOnlyList<Figure>> ShelfAsync(string userId) => Task.FromResult<IReadOnlyList<Figure>>([.. _figures.Where(k => k.UserId == userId).Select(k => k.Figure)]);

    public Task<bool> AddAsync(string userId, Figure figure, int most, DateTimeOffset at)
    {
        if (_figures.Count(k => k.UserId == userId) >= most || _figures.Any(k => k.UserId == userId && k.Figure.Id == figure.Id))
        {
            return Task.FromResult(false);
        }

        _figures.Add(new Kept(userId, figure, at));
        return Task.FromResult(true);
    }

    public async Task<bool> ChangeAsync(string userId, Figure figure, DateTimeOffset at)
    {
        if (WhileChanging is { } meanwhile)
        {
            await meanwhile();
        }

        var i = _figures.FindIndex(k => k.UserId == userId && k.Figure.Id == figure.Id);

        if (i >= 0)
        {
            _figures[i] = new Kept(userId, figure, at);
        }

        return i >= 0;
    }

    public Task RemoveAsync(string userId, string figureId)
    {
        _links.RemoveAll(l => l.UserId == userId && l.FigureId == figureId);
        _figures.RemoveAll(k => k.UserId == userId && k.Figure.Id == figureId);
        return Task.CompletedTask;
    }

    public Task ClearAsync(string userId)
    {
        _links.RemoveAll(l => l.UserId == userId);
        _figures.RemoveAll(k => k.UserId == userId);
        return Task.CompletedTask;
    }

    public Task UseAsync(string userId, DateTimeOffset at)
    {
        for (var i = 0; i < _figures.Count; i++)
        {
            _figures[i] = _figures[i].UserId == userId ? _figures[i] with { Used = at } : _figures[i];
        }

        return Task.CompletedTask;
    }

    public Task<string?> LinkOfAsync(string userId, string figureId, string print) => Task.FromResult(_links.FirstOrDefault(l => l.UserId == userId && l.FigureId == figureId && l.Print == print)?.Key);

    public Task LinkAsync(string key, string userId, string figureId, string print, Figure shared, DateTimeOffset at)
    {
        _links.Add(new Link(key, userId, figureId, print, shared, at));
        return Task.CompletedTask;
    }

    public Task<Linked?> LinkedAsync(string key) => Task.FromResult(_links.FirstOrDefault(l => l.Key == key) is { } link ? new Linked(link.UserId, link.FigureId, link.Figure) : null);

    public Task VisitedAsync(string key, DateTimeOffset at)
    {
        for (var i = 0; i < _links.Count; i++)
        {
            _links[i] = _links[i].Key == key ? _links[i] with { Used = at } : _links[i];
        }

        return Task.CompletedTask;
    }

    public Task<bool> HasLinksAsync(string userId, string figureId) => Task.FromResult(_links.Any(l => l.UserId == userId && l.FigureId == figureId));

    public Task UnlinkAsync(string userId, string figureId)
    {
        _links.RemoveAll(l => l.UserId == userId && l.FigureId == figureId);
        return Task.CompletedTask;
    }

    public Task<int> CountAsync(string userId, DateOnly day, Use use) => Task.FromResult(_counts[(userId, day, use)] = _counts.GetValueOrDefault((userId, day, use)) + 1);

    public Task<int> CountedAsync(string userId, DateOnly day, Use use) => Task.FromResult(_counts.GetValueOrDefault((userId, day, use)));

    public Task<(int Figures, int Links)> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
    {
        // The tables also lose the links whose figure is gone. This shelf keeps them, so that only Keeper stands between such a link and a visitor
        var links = _links.RemoveAll(l => l.Used < since);
        var figures = _figures.RemoveAll(k => k.Used < since);

        foreach (var old in _cleared.Where(c => c.Value < marksSince).Select(c => c.Key).ToList())
        {
            _cleared.Remove(old);
        }

        foreach (var old in _counts.Keys.Where(k => k.Item2 < today).ToList())
        {
            _counts.Remove(old);
        }

        return Task.FromResult((figures, links));
    }
}

/// <summary>A reader that says what the test tells it to, and remembers what it was shown.</summary>
public sealed class Reader : IChecker
{
    public bool Verdict { get; set; } = true;

    public bool IsBroken { get; set; }

    public List<string> Read { get; } = [];

    public List<byte[]> Seen { get; } = [];

    /// <summary>Awaited while the figure is being read, so that a test can let something else happen in between.</summary>
    public Func<Task>? WhileReading { get; set; }

    public async Task<bool> IsFineAsync(string words, byte[] picture)
    {
        Read.Add(words);
        Seen.Add(picture);

        if (WhileReading is { } meanwhile)
        {
            await meanwhile();
        }

        return IsBroken ? throw new TimeoutException("No answer") : Verdict;
    }
}

/// <summary>A clock that the test sets.</summary>
public sealed class Clock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;
}
