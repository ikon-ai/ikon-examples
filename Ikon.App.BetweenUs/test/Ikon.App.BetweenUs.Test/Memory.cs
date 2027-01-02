/// <summary>A store in memory that does what the database does in its statements: it counts up to the limit it is given and not past it, shows a holder only the lines that holder may read, and deletes a transcript when nobody holds it.</summary>
internal sealed class Memory : IStore
{
    public Dictionary<(string UserId, DateOnly Day, Costly What), int> Used { get; } = [];

    public Dictionary<string, Choice> Choices { get; } = [];

    public Dictionary<string, (Kept Kept, DateTimeOffset Expires)> Transcripts { get; } = [];

    public HashSet<(string Id, string UserId)> Holders { get; } = [];

    public Dictionary<string, DateTimeOffset> Forgotten { get; } = [];

    /// <summary>Runs after a transcript is written and before the caller goes on, as a deletion in another conversation would.</summary>
    public Func<Task>? AfterWrite { get; set; }

    public Dictionary<string, DateTimeOffset> Chosen { get; } = [];

    public Task<bool> TakeAsync(string userId, DateOnly day, Costly what, int amount, int most)
    {
        var used = Used.GetValueOrDefault((userId, day, what));

        if (amount < 0 || used + (long)amount > most)
        {
            return Task.FromResult(false);
        }

        Used[(userId, day, what)] = used + amount;
        return Task.FromResult(true);
    }

    public Task<Choice?> ChoiceAsync(string userId) => Task.FromResult(Choices.GetValueOrDefault(userId));

    public Task ChooseAsync(string userId, Choice choice, DateTimeOffset at)
    {
        Choices[userId] = choice;
        Chosen[userId] = at;
        return Task.CompletedTask;
    }

    public async Task WriteAsync(Kept kept, IReadOnlyCollection<string> holders, DateTimeOffset expires)
    {
        Holders.RemoveWhere(h => h.Id == kept.Id);
        Transcripts[kept.Id] = (kept, expires);

        foreach (var holder in holders)
        {
            Holders.Add((kept.Id, holder));
        }

        if (AfterWrite is { } then)
        {
            AfterWrite = null;
            await then();
        }
    }

    public Task<IReadOnlyList<KeptTitle>> TitlesAsync(string userId, DateTimeOffset now) => Task.FromResult<IReadOnlyList<KeptTitle>>(
    [
        .. Transcripts.Values
            .Where(t => t.Expires > now && Holders.Contains((t.Kept.Id, userId)))
            .OrderByDescending(t => t.Kept.At)
            .Select(t => new KeptTitle(t.Kept.Id, t.Kept.At, t.Kept.Near, t.Kept.Far, t.Kept.Lines.Count)),
    ]);

    public Task<Kept?> ReadAsync(string userId, string id, DateTimeOffset now, DateTimeOffset expires)
    {
        if (!Transcripts.TryGetValue(id, out var found) || found.Expires <= now || !Holders.Contains((id, userId)))
        {
            return Task.FromResult<Kept?>(null);
        }

        Transcripts[id] = (found.Kept, expires);
        return Task.FromResult<Kept?>(found.Kept with { Lines = [.. found.Kept.Lines.Where(l => l.OnlyFor == null || l.OnlyFor == userId)] });
    }

    public Task LetGoAsync(string userId, string id)
    {
        Holders.Remove((id, userId));

        if (Transcripts.TryGetValue(id, out var found))
        {
            Transcripts[id] = (found.Kept with { Lines = [.. found.Kept.Lines.Where(l => l.OnlyFor != userId)] }, found.Expires);
        }

        DeleteUnheld();
        return Task.CompletedTask;
    }

    public Task TakeOutAsync(string id, string userId)
    {
        Holders.Remove((id, userId));

        if (Transcripts.TryGetValue(id, out var found))
        {
            Transcripts[id] = (found.Kept with { Lines = [.. found.Kept.Lines.Where(l => l.By != userId && l.OnlyFor != userId)] }, found.Expires);
        }

        DeleteUnheld();
        return Task.CompletedTask;
    }

    public Task DropAsync(string id)
    {
        Holders.RemoveWhere(h => h.Id == id);
        Transcripts.Remove(id);
        return Task.CompletedTask;
    }

    public Task ClearAsync(string userId)
    {
        Choices.Remove(userId);
        Chosen.Remove(userId);
        Holders.RemoveWhere(h => h.UserId == userId);

        foreach (var (id, found) in Transcripts.ToList())
        {
            Transcripts[id] = (found.Kept with { Lines = [.. found.Kept.Lines.Where(l => l.By != userId && l.OnlyFor != userId)] }, found.Expires);
        }

        DeleteUnheld();
        return Task.CompletedTask;
    }

    public Task MarkForgottenAsync(string userId, DateTimeOffset at)
    {
        Forgotten[userId] = at;
        return Task.CompletedTask;
    }

    public Task<DateTimeOffset?> ForgottenAtAsync(string userId) => Task.FromResult(Forgotten.TryGetValue(userId, out var at) ? at : (DateTimeOffset?)null);

    public Task<int> SweepAsync(DateTimeOffset now, DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
    {
        var expired = Transcripts.Where(t => t.Value.Expires <= now).Select(t => t.Key).ToList();

        foreach (var id in expired)
        {
            Transcripts.Remove(id);
            Holders.RemoveWhere(h => h.Id == id);
        }

        foreach (var userId in Chosen.Where(c => c.Value < since).Select(c => c.Key).ToList())
        {
            Chosen.Remove(userId);
            Choices.Remove(userId);
        }

        foreach (var key in Used.Keys.Where(k => k.Day < today).ToList())
        {
            Used.Remove(key);
        }

        foreach (var userId in Forgotten.Where(f => f.Value < marksSince).Select(f => f.Key).ToList())
        {
            Forgotten.Remove(userId);
        }

        return Task.FromResult(expired.Count);
    }

    private void DeleteUnheld()
    {
        foreach (var id in Transcripts.Keys.Where(id => Holders.All(h => h.Id != id)).ToList())
        {
            Transcripts.Remove(id);
        }
    }
}
