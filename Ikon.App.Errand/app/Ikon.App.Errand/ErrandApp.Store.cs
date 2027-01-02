/// <summary>Keeps errands in the app's private files, through <see cref="Shelf"/>.</summary>
public partial class ErrandApp : IKeep
{
    // One write at a time, or an older state could be written over a newer one
    private readonly SemaphoreSlim _pen = new(1);
    private Shelf? _shelf;
    private int _isKeeping;

    private Shelf Stored => _shelf ??= new Shelf(new PrivateFiles(app), TimeProvider.System, text => Log.Instance.Warning(text));

    /// <summary>The app's private files, where IKON deletes each file at the time it was written with.</summary>
    private sealed class PrivateFiles(IApp<SessionIdentity, ClientParameters> app) : IFiles
    {
        public async Task<string?> ReadAsync(string path) => await app.Files.Private.ExistsAsync(path) ? await app.Files.Private.ReadTextAsync(path) : null;

        public Task WriteAsync(string path, string text, DateTimeOffset expires) =>
            app.Files.Private.WriteTextAsync(path, text, new AppFileWriteOptions { MimeType = "application/json", IsTemporary = true, ExpiresAt = expires });

        public async Task DeleteAsync(string path)
        {
            if (await app.Files.Private.ExistsAsync(path))
            {
                await app.Files.Private.DeleteAsync(path, permanently: true);
            }
        }

        public Task DeleteFolderAsync(string folder) => app.Files.Private.DeleteFolderAsync(folder, permanently: true);

        public async Task<IReadOnlyList<string>> ListAsync(string folder) => [.. (await app.Files.Private.ListAsync(folder)).Select(f => f.Path)];
    }

    private static Errand ReadSample()
    {
        using var file = typeof(ErrandApp).Assembly.GetManifestResourceStream("sample.json")!;
        return JsonSerializer.Deserialize<Errand>(file, Shelf.Json)!;
    }

    /// <summary>Looks for the errand of this room, and goes on with it if there is one.</summary>
    private void FetchRoom()
    {
        lock (_gate)
        {
            if (_fetching.IsCompleted && _errand.Value == null)
            {
                _reach.Value = Reach.Looking;
                _fetching = Task.Run(FetchRoomAsync);
            }
        }
    }

    private async Task FetchRoomAsync()
    {
        if (Room.Length == 0)
        {
            _reach.Value = Reach.Known;
            return;
        }

        var (reach, errand, problem) = await Arrival.FetchAsync(() => Stored.ReadAsync(Room), TimeProvider.System);

        if (problem != null)
        {
            Log.Instance.Warning($"The errand in {Shelf.FolderOf(Room)} could not be reached, and its page says so: {problem.Message}");
        }

        if (errand != null)
        {
            TakeUp(errand);
        }

        _reach.Value = reach;
    }

    /// <summary>Looks for a shared replay for one page.</summary>
    private void FetchReplay(int client, string id)
    {
        _replayReach.SetFor(client, Reach.Looking);
        Task.Run(async () =>
        {
            var (reach, replay, problem) = await Arrival.FetchAsync(() => Stored.ReadReplayAsync(id), TimeProvider.System);

            if (problem != null)
            {
                Log.Instance.Warning($"A shared replay could not be reached, and its page says so: {problem.Message}");
            }

            _replay.SetFor(client, replay);
            _replayReach.SetFor(client, reach);

            if (reach == Reach.Known && replay == null)
            {
                _problem.SetFor(client, "That errand is gone. Here is another one.");
            }
        }).ObserveInBackground();
    }

    private void FetchAgain()
    {
        if (_replayReach.Value == Reach.Away && app.ClientParameters.Replay is { Length: > 0 } replay)
        {
            FetchReplay(ReactiveScope.ClientId, replay);
        }

        if (_reach.Value == Reach.Away)
        {
            FetchRoom();
        }
    }

    /// <summary>Reads a person's own list for the page that they opened.</summary>
    private void FetchMine(int client, string userId) =>
        Task.Run(async () =>
        {
            try
            {
                _mine.SetFor(client, [.. (await Stored.MineAsync(HashOf(userId))).Select(m => new Mine(m.Room, m.Title, m.SentAt))]);
            }
            catch (Exception e)
            {
                // The page works without the list, and the next page that the person opens reads it again
                Log.Instance.Warning($"The list of errands of the person on client {client} could not be read, so it stays empty: {e.Message}");
            }
        }).ObserveInBackground();

    /// <summary>Writes the errand in a moment, together with what happens until then.</summary>
    private void KeepSoon()
    {
        if (Interlocked.Exchange(ref _isKeeping, 1) == 0)
        {
            Task.Run(async () =>
            {
                await Task.Delay(800);
                Interlocked.Exchange(ref _isKeeping, 0);
                await KeepAsync();
            }).ObserveInBackground();
        }
    }

    private async Task KeepAsync()
    {
        await _pen.WaitAsync();

        try
        {
            // Without its mark it was deleted from another page, together with everything else of its owner
            if (_errand.Value is { } errand && !await Stored.KeepAsync(errand, Room))
            {
                LetGo();
            }
        }
        catch (Exception e)
        {
            // The next step writes it again
            Log.Instance.Warning($"Errand {_errand.Value?.Id} was not saved: {e.Message}");
        }
        finally
        {
            _pen.Release();
        }
    }

    // A runner of an errand that was deleted or sent again meanwhile would write into the files of the next one
    public Task WritePageAsync(string errand, int page, PageText text) => _errand.Value?.Id == errand ? Stored.WritePageAsync(Room, page, text) : Task.CompletedTask;

    public Task<PageText?> ReadPageAsync(string errand, int page) => Stored.ReadPageAsync(Room, page);

    /// <summary>Puts the errand in its owner's list and into the room. Whoever had the room before loses their mark on it.</summary>
    private async Task ListAsync(Errand errand, string userId, string room, Errand? before = null)
    {
        await Stored.ListAsync(errand, room, before);

        if (errand.Owner == HashOf(userId))
        {
            _mine.Value = [new Mine(room, errand.Wish, errand.SentAt.ToUnixTimeMilliseconds()), .. _mine.Value.Where(m => m.Room != room).Take(Limits.MostKept - 1)];
        }
    }

    // ---------- sharing ----------

    /// <summary>Makes a replay that a link opens, without a way into the room.</summary>
    private async Task<string> ShareAsync()
    {
        if (_errand.Value is not { Stage: Stage.Done } errand)
        {
            throw new UserException("Wait until the hares are back.");
        }

        if (errand.ShareId.Length == 0)
        {
            errand = Out.Share(NewId());
            await KeepAsync();
        }

        await KeepReplayAsync();
        return app.JoinUrl(new { room = NewId()[..10], replay = errand.ShareId });
    }

    /// <summary>Writes the replay of a shared errand as the errand is now.</summary>
    private async Task KeepReplayAsync()
    {
        await _pen.WaitAsync();

        try
        {
            // It may have been deleted while this waited
            if (_errand.Value is { Stage: Stage.Done, ShareId.Length: > 0 } errand)
            {
                await Stored.WriteReplayAsync(errand);
            }
        }
        finally
        {
            _pen.Release();
        }
    }

    // ---------- deleting ----------

    private string? WhyNotDelete => _errand.Value == null ? "There is no errand here yet." : !IsMine ? "Only the person who sent this errand can delete it." : null;

    /// <summary>Deletes the errand with its pages and its replay.</summary>
    private async Task DeleteAsync()
    {
        if (WhyNotDelete is { } reason)
        {
            throw new UserException(reason);
        }

        var errand = _errand.Value!;

        // Whatever is on its way for the errand ends here, so nothing is written after the files are gone
        _dispatcher!.Stop();
        await _running;
        await _pen.WaitAsync();

        try
        {
            LetGo();
            await Stored.DeleteAsync(errand, Room);
        }
        finally
        {
            _pen.Release();
        }

        _mine.Value = [.. _mine.Value.Where(m => m.Room != Room)];
    }

    /// <summary>Deletes every errand that the person sent from any room. Rooms that are open elsewhere let go of theirs at the next thing that happens there.</summary>
    private async Task DeleteAllAsync()
    {
        var userId = ReactiveScope.UserId;

        if (IsMine)
        {
            await DeleteAsync();
        }

        await Stored.DeleteAllOfAsync(HashOf(userId));
        _mine.Value = [];
    }

    /// <summary>The room is free again, and whatever is still on its way for the errand counts for nothing.</summary>
    private void LetGo()
    {
        _dispatcher?.Stop();
        _dispatcher = null;
        _errand.Value = null;
    }

    /// <summary>What a person has used today is their own state, which IKON deletes itself. Their errands are not.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => Stored.DeleteAllOfAsync(HashOf(args.UserId));
}
