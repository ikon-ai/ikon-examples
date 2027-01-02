/// <summary>What is kept in files: a person's keepsakes, and the replays they share. Game/Keeper.cs writes them.</summary>
public partial class InsideJobApp
{
    private sealed class PrivateFiles(AppFileTree files) : IShelf
    {
        // Overwritten and deleted content goes at once, so that deleting really deletes
        private static readonly AppFileWriteOptions Options = new() { IsTemporary = true, MimeType = "application/json" };

        public async Task<string?> ReadAsync(string path) => await files.ExistsAsync(path) ? await files.ReadTextAsync(path) : null;

        public Task WriteAsync(string path, string text) => files.WriteTextAsync(path, text, Options);

        public Task DeleteAsync(string path) => files.DeleteAsync(path, permanently: true);

        public Task DeleteFolderAsync(string folder) => files.DeleteFolderAsync(folder, permanently: true);
    }

    /// <summary>Tells the app's other instances that somebody deleted their data.</summary>
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly Keeper _keeper = new(new PrivateFiles(app.Files.Private));
    private readonly ClientReactive<Replay?> _watching = new(null);

    /// <summary>What the link to the replay that somebody has just shared ends with.</summary>
    private readonly ClientReactive<string?> _link = new(null);

    /// <summary>Whether the replay that somebody watches is one they shared themselves.</summary>
    private readonly ClientReactive<bool> _isOwn = new(false);
    private readonly ClientReactive<bool> _isForgetting = new(false);

    /// <summary>The link of the shared replay that a page watches.</summary>
    private readonly ConcurrentDictionary<int, string> _opened = new();

    private static int Today => DateOnly.FromDateTime(DateTime.UtcNow).DayNumber;

    private Keepsakes KeepsakesOf(int client) => _kept.TryGetValue(client, out var kept) ? kept.Keepsakes : Keepsakes.None;

    private string? FolderOf(int client) => _kept.TryGetValue(client, out var kept) ? Keeper.FolderOf(kept.UserId) : null;

    /// <param name="begunAt">When the thing to keep began. What began before the person deleted their data is not kept.</param>
    private async Task KeepAsync(int client, DateTimeOffset begunAt, Func<Keepsakes, Keepsakes> change)
    {
        if (!_kept.TryGetValue(client, out var kept) || await _keeper.ChangeAsync(kept.UserId, begunAt, change) is not { } after || _keeper.IsForgotten(kept.UserId, begunAt))
        {
            return;
        }

        // Every page of the person in this room has the same keepsakes
        foreach (var page in _kept.Where(k => k.Value.UserId == kept.UserId).Select(k => k.Key))
        {
            _kept[page] = (kept.UserId, after);
            _made.SetFor(page, [.. after.Made]);
        }
    }

    private Task RememberAsync(GuardCard guard, string said, Outcome outcome, DateTimeOffset begunAt)
    {
        var met = new Met(_plan.Blueprint.Id, guard.Name, Words.Beginning(said, 90), outcome == Outcome.LetGo) { Room = Room };
        return KeepAsync(Sneaker, begunAt, k => k.Remember(met));
    }

    // ---------- replays ----------

    private void Finish()
    {
        lock (_gate)
        {
            var replay = _recorder!.Finish(Guid.NewGuid().ToString("n")[..16], Find(Sneaker)?.Name ?? Replay.Anybody, FolderOf(Sneaker));
            _scene.Value = _scene.Value with { IsOver = true, IsDone = _job.Phase == JobPhase.Done, Talk = null, Replay = replay };
        }
    }

    private async Task ShareAsync(Replay replay)
    {
        if (await _keeper.ShareAsync(ReactiveScope.UserId, DateTimeOffset.UtcNow, replay, Today) is { } link)
        {
            _link.Value = link;
        }
    }

    /// <summary>Takes back the replay that was just shared.</summary>
    private async Task StopSharingAsync()
    {
        if (_link.Value is { } link)
        {
            await UnshareAsync(link);
            _link.Value = null;
        }
    }

    /// <summary>Somebody who watches a replay that they shared themselves deletes it.</summary>
    private async Task DeleteWatchedAsync()
    {
        if (_opened.TryGetValue(ReactiveScope.ClientId, out var link))
        {
            await UnshareAsync(link);
        }
    }

    private async Task UnshareAsync(string link)
    {
        OnlyHumansAct.Require("delete a replay");

        if (await _keeper.UnshareAsync(ReactiveScope.UserId, link))
        {
            Close(opened => opened == link);
        }
    }

    /// <summary>Whoever watches a replay that is gone is back in the job.</summary>
    private void Close(Func<string, bool> isGone)
    {
        foreach (var (client, _) in _opened.Where(o => isGone(o.Value)))
        {
            _opened.TryRemove(client, out _);
            _watching.SetFor(client, null);
            _isOwn.SetFor(client, false);
        }
    }

    private async Task OpenReplayAsync(int client, string userId, string link)
    {
        Replay? replay = null;

        try
        {
            replay = await _keeper.OpenAsync(link, Today);
        }
        catch (Exception e)
        {
            // They get a job of their own, as for a replay that is gone
            Log.Instance.Warning($"A shared replay could not be read in room {Room}: {e.Message}");
        }

        if (replay == null)
        {
            _problem.SetFor(client, "That replay is gone. Here is a job of your own.");
            return;
        }

        _opened[client] = link;
        _isOwn.SetFor(client, Keeper.FolderIn(link) == Keeper.FolderOf(userId));
        _watching.SetFor(client, replay);
    }

    // ---------- deleting ----------

    private async Task ForgetMeAsync()
    {
        OnlyHumansAct.Require("delete data");
        _isForgetting.Value = false;
        _problem.Value = null;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>A person's name, their talks, buildings and shared replays are all in one folder. The count of the day goes too, because the account is gone.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args)
    {
        _used.ClearFor(args.UserId);
        await ForgetEverywhereAsync(args.UserId);
    }

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        await ForgetAsync(userId, now);
        await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds()));
    }

    /// <summary>Another room may have written something of theirs just before it heard, so each one deletes again after its last write.</summary>
    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At)).ObserveInBackground();

    private async Task HearForgottenAsync(string userId, DateTimeOffset at)
    {
        try
        {
            await ForgetAsync(userId, at);
        }
        catch (Exception e)
        {
            // The room that they asked has deleted the folder, and here nothing from before is written any more
            Log.Instance.Warning($"Room {Room} could not delete again what {Keeper.FolderOf(userId)} deleted: {e.Message}");
        }
    }

    private async Task ForgetAsync(string userId, DateTimeOffset now)
    {
        // From here on nothing from before is written
        var deleting = _keeper.ForgetAsync(userId, now);
        var folder = Keeper.FolderOf(userId);
        var pages = _kept.Where(k => k.Value.UserId == userId).Select(k => k.Key).ToArray();

        foreach (var page in pages)
        {
            _kept[page] = (userId, Keepsakes.None);
            _made.SetFor(page, []);
            _link.SetFor(page, null);
        }

        lock (_gate)
        {
            foreach (var page in pages)
            {
                _people.Value = [.. _people.Value.Select(p => p.Id == page ? p with { Name = Crew.FreeName(_people.Value.RemoveAll(q => q.Id == page)) } : p)];
            }

            _recorder?.Forget(folder);
            _scene.Value = _scene.Value with { Replay = _scene.Value.Replay?.Without(folder) };
        }

        foreach (var page in pages)
        {
            _nameDraft.SetFor(page, Find(page)?.Name ?? "");
        }

        Close(link => Keeper.FolderIn(link) == folder);
        await deleting;
    }

    /// <summary>What nobody has used or opened for 90 days is deleted: keepsakes and shared replays.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task ForgetOldAsync()
    {
        var files = new List<(string Path, DateTimeOffset WrittenAt)>();

        await foreach (var entry in app.Files.Private.EnumerateAsync("people"))
        {
            if (entry is { IsShipped: false, LastModified: { } writtenAt })
            {
                files.Add((entry.Path, writtenAt));
            }
        }

        var old = Keeper.Old(files, DateTimeOffset.UtcNow).ToList();

        foreach (var path in old)
        {
            await app.Files.Private.DeleteAsync(path, permanently: true);
        }

        if (old.Count > 0)
        {
            Log.Instance.Info($"{old.Count} files that nobody had used for {Keeper.KeptFor.TotalDays:0} days were deleted");
        }
    }
}
