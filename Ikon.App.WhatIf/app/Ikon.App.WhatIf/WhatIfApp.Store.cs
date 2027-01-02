/// <summary>Keeps, sends and deletes. <see cref="Cabinet"/> knows where everything is.</summary>
public partial class WhatIfApp
{
    private static readonly TimeSpan SummaryLasts = TimeSpan.FromHours(2);

    private readonly Cabinet _cabinet = new(new Tree(app.Files.Private), TimeProvider.System);

    private sealed class Tree(AppFileTree files) : ITree
    {
        public async Task<string?> ReadAsync(string path)
        {
            try
            {
                return await files.ReadTextAsync(path);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }

        // Every change writes the room again, and what it was before that is not worth keeping
        public Task WriteAsync(string path, string text) => files.WriteTextAsync(path, text, new AppFileWriteOptions { MimeType = "application/json", IsTemporary = true });

        public Task DeleteAsync(string path) => files.DeleteAsync(path, permanently: true);

        public async Task<IReadOnlyList<(string Path, DateTimeOffset At)>> ListAsync(string folder) => [.. (await files.ListAsync(folder)).Where(f => !f.IsShipped).Select(f => (f.Path, f.LastModified ?? DateTimeOffset.UtcNow))];
    }

    private static bool IsId(string id) => id.Length == 24 && id.All(char.IsAsciiHexDigitLower);

    /// <summary>How often the room was emptied. What began before that must not fill it again.</summary>
    private int _emptied;

    /// <summary>Whether the kept room was read. Until then nothing is written, or the room as it was would be lost.</summary>
    private volatile bool _isOpen;

    /// <summary>The last write failed, and the clock tries again.</summary>
    private volatile bool _isUnsaved;

    private readonly SemaphoreSlim _opening = new(1);

    /// <summary>Reads the kept room. It is tried again whenever somebody joins, until it works.</summary>
    private async Task OpenRoomAsync()
    {
        await _opening.WaitAsync();

        try
        {
            if (_isOpen)
            {
                return;
            }

            if (Room is { } room && await _cabinet.ReadRoomAsync(room) is { } kept)
            {
                lock (_gate)
                {
                    _authors.Value = kept.Authors;
                    _history.Value = kept.History;
                }

                Show(isNewDay: true);
                TellPlainly("");
            }

            _isOpen = true;
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Room {Room} could not be read: {e.GetType().Name}");
        }
        finally
        {
            _opening.Release();
        }

        // Opening a business counts as using it, so its ninety days begin again
        await KeepAsync();
    }

    /// <summary>Writes the room as it is now.</summary>
    /// <returns>False when the room was emptied, because one of its authors deleted their data.</returns>
    private async Task<bool> KeepAsync()
    {
        if (Room is not { } room || !_isOpen)
        {
            return true;
        }

        try
        {
            if (!await _cabinet.SaveRoomAsync(room, KeptNow))
            {
                StartOver();
                return false;
            }

            _isUnsaved = false;
        }
        catch (Exception e)
        {
            // The clock writes it again
            _isUnsaved = true;
            Log.Instance.Warning($"Room {room} was not saved: {e.GetType().Name}");
        }

        return true;

        Kept? KeptNow()
        {
            lock (_gate)
            {
                return _authors.Value.Count == 0 ? null : new Kept(_authors.Value, _history.Value);
            }
        }
    }

    private async Task KeepAndListAsync()
    {
        if (await KeepAsync())
        {
            ListMine();
        }
    }

    // Every write is an update, because the same person may have another room open
    private void UpdateMine(Func<IReadOnlyList<Listed>, IEnumerable<Listed>> change) =>
        _mine.Update(mines => new Mines([.. change([.. mines.All.Select(m => new Listed(m.Room, m.Name, DateOnly.FromDayNumber(m.Day)))]).Select(m => new Mine(m.Room, m.Name, m.Day.DayNumber))]));

    /// <summary>Puts the room in the person's own list.</summary>
    private void ListMine()
    {
        if (Room is { } room)
        {
            var listed = new Listed(room, Board.Business.Name, Today);
            UpdateMine(all => Listed.Put(all, listed));
        }
    }

    /// <summary>For somebody who joins: a room that is theirs is used again, and one that was deleted leaves their list.</summary>
    private async Task TidyMineAsync()
    {
        if (!_isOpen)
        {
            _problem.Value = "This business couldn’t be opened just now. Reload the page in a moment. Changes made here until then are not kept.";
            return;
        }

        if (IsMine)
        {
            ListMine();
        }
        else if (_authors.Value.Count == 0)
        {
            await _mine.LoadForAsync(ReactiveScope.UserId);

            if (_mine.Value.All.Any(m => m.Room == Room))
            {
                UpdateMine(all => all.Where(m => m.Room != Room));
            }
        }
    }

    /// <summary>The page shows the first example again, and belongs to nobody.</summary>
    private void StartOver()
    {
        lock (_gate)
        {
            _emptied++;
            _authors.Value = [];
            _offer.Value = null;
            _history.Value = History.Of(Board.Of(Examples.All[0].Business));
            Show(isNewDay: true);
            TellPlainly("");
        }
    }

    /// <summary>A copy that others can open and change without touching this one.</summary>
    private async Task SendCopyAsync()
    {
        var id = NewId();
        SentCopy copy;

        lock (_gate)
        {
            // It holds the words of everybody whose room this is, so it goes when one of them deletes their data
            copy = new SentCopy(Author.Join(_authors.Value, Me, DateTimeOffset.UtcNow), Board.Business, Board.WhatIf);
        }

        if (!await _cabinet.SendCopyAsync(id, copy))
        {
            StartOver();
            throw new UserException("Somebody deleted this business meanwhile.");
        }

        _copyLink.Value = app.JoinUrl(new { copy = id });
    }

    /// <summary>Opens a copy in this room, unless the room has something of its own already, as after a reload.</summary>
    private async Task OpenCopyAsync(string id, int client)
    {
        if (!_isOpen || _authors.Value.Count > 0 || !IsId(id))
        {
            return;
        }

        SentCopy? copy;

        try
        {
            copy = await _cabinet.ReadCopyAsync(id);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Copy {id} could not be read: {e.GetType().Name}");
            _problem.Value = "That copy couldn’t be opened just now. Reload the page in a moment.";
            return;
        }

        if (copy == null)
        {
            _problem.Value = "That copy is gone. Here is another business.";
            return;
        }

        lock (_gate)
        {
            // Somebody else may have begun here while it was read, and who has left needs no room
            if (_authors.Value.Count > 0 || !_hands.IsHere(client))
            {
                return;
            }

            var kept = Kept.From(copy, Me, DateTimeOffset.UtcNow);
            _authors.Value = kept.Authors;
            _history.Value = kept.History;
            Show(isNewDay: true);
            TellPlainly("");
        }

        await KeepAndListAsync();
    }

    /// <summary>The page to print or send, as a PDF.</summary>
    private async Task<string?> MakeSummaryAsync()
    {
        if (Counted is not var (season, whatIf, outlook))
        {
            _problem.Value = "The results are still being worked out. Try again in a moment.";
            return null;
        }

        try
        {
            // It costs about as much as a question
            await UseAsync(Costly.Question);
            var html = Summary.Html(season.Now, whatIf, season.NowResult, season.ThenResult, outlook);
            var pdf = await FileConverter.ConvertToPdfAsync(Encoding.UTF8.GetBytes(html), "summary.html");
            var file = new AssetUri(AssetClass.CloudFilePrivate, $"summaries/{Me}/{NewId()}.pdf");
            await Asset.Instance.SetBytesAsync(file, await pdf.GetDataAsync(), new AssetMetadata(mimeType: "application/pdf", expiresAt: DateTime.UtcNow + SummaryLasts));
            return (await Asset.Instance.GetMetadataAsync(file)).Url;
        }
        catch (UserException e)
        {
            _problem.Value = e.Message;
            return null;
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The summary of room {Room} was not made: {e.GetType().Name}");
            _problem.Value = "The PDF couldn’t be made. Try again.";
            return null;
        }
    }

    private bool IsMine => _authors.Value.Any(a => a.Who == Me);

    private async Task DeleteAsync()
    {
        if (!IsMine || Room is not { } room)
        {
            throw new UserException("Only the person who made this business can delete it.");
        }

        var (authors, history) = (_authors.Value, _history.Value);

        // First, or a write that waits would bring the file back
        StartOver();
        var emptied = _emptied;

        try
        {
            await _cabinet.DeleteRoomAsync(room, authors);
        }
        catch
        {
            lock (_gate)
            {
                // It is still there, so it stays on the page too, unless something new has begun
                if (emptied == _emptied && _authors.Value.Count == 0)
                {
                    _authors.Value = authors;
                    _history.Value = history;
                    Show(isNewDay: true);
                    TellPlainly("");
                }
            }

            throw;
        }

        UpdateMine(all => all.Where(m => m.Room != room));
    }

    /// <summary>Deletes everything the app knows about the person who presses. Only the day's count stays, or deleting would lift the limit.</summary>
    private async Task DeleteMineAsync()
    {
        var isHere = IsMine;
        var me = Me;
        UpdateMine(_ => []);
        _words.Value = "";
        _copyLink.Value = null;

        if (isHere)
        {
            StartOver();
        }

        await _cabinet.EraseAsync(me);
    }

    /// <summary>A person's list and limits are their own state, which IKON deletes itself. Their businesses and copies are files.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => _cabinet.EraseAsync(HashOf(args.UserId));

    [Scheduled(Weekly = "Monday 04:00", TimeZone = "UTC")]
    internal async Task ForgetOldAsync()
    {
        if (await _cabinet.ForgetOldAsync() is > 0 and var count)
        {
            Log.Instance.Info($"{count} businesses that nobody opened for {Cabinet.Lifetime.Days} days were deleted");
        }
    }
}
