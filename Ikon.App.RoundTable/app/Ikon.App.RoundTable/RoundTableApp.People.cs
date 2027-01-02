/// <summary>A person's memos, their links, and how a person is forgotten.</summary>
public partial class RoundTableApp
{
    /// <summary>The memo that a page was opened to read, or that its owner opened from their list. IsLoaded is false while the memo is being read, so that the page can tell this from a memo that is gone.</summary>
    private sealed record MemoPage(bool IsLoaded, string? Id, Memo? Memo, bool IsShared, bool IsMine, bool IsFailed);

    private readonly ClientReactive<MemoPage?> _memoPage = new(null);

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<MemoCard>> _memos = new([]);

    private async Task OpenMemoPageAsync(int client, string userId, string id)
    {
        // What cannot be an id is not looked up, and its page says that the memo is gone
        if (!Stored.MayBeId(id))
        {
            _memoPage.SetFor(client, new MemoPage(true, null, null, false, false, false));
            return;
        }

        _memoPage.SetFor(client, new MemoPage(false, id, null, false, false, false));

        try
        {
            var found = await ReadMemoAsync(id, userId).WaitAsync(LongestRead);

            // The page may have been closed while the database was slow, or may have opened another memo since
            if (app.Clients[client] != null && IsOpening(client, id))
            {
                _memoPage.SetFor(client, new MemoPage(true, id, found?.Memo, found?.IsShared ?? false, found?.IsMine ?? false, false));
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Memo {Short(id)} could not be read for user {userId}: {e.GetType().Name}");

            if (app.Clients[client] != null && IsOpening(client, id))
            {
                _memoPage.SetFor(client, new MemoPage(true, id, null, false, false, true));
            }
        }
    }

    /// <summary>Whether the page still waits for this memo. A slow read must not replace a memo that was opened after it.</summary>
    private bool IsOpening(int client, string id) => _memoPage.ValueFor(client) is { IsLoaded: false } page && page.Id == id;

    private async Task LoadMemosAsync(string userId)
    {
        if (userId != UserId)
        {
            return;
        }

        try
        {
            _memos.Value = await ReadMemosAsync(userId).WaitAsync(LongestRead);
        }
        catch (Exception e)
        {
            // The table works without the list. It is read again after the next memo
            Log.Instance.Warning($"The memos of user {userId} could not be listed: {e.GetType().Name}");
        }
    }

    /// <summary>Gives a memo a link, after a safety model has read all of it. A memo that could not be checked gets none.</summary>
    private async Task ShareAsync(string id, Memo memo)
    {
        var userId = ReactiveScope.UserId;

        if (await WhyNotAsync(userId, Costly.Share) is { } reason)
        {
            throw new UserException(reason);
        }

        var everything = string.Join("\n", memo.Agree.Concat(memo.Stands.Select(s => s.Mind)).Concat(memo.Sides.Select(s => s.Why)).Append(memo.Decision).Append(memo.Proposal).Append(memo.First).Where(t => t.Length > 0));

        switch (await CheckAsync(everything))
        {
            case Checked.Refused:
                throw new UserException("This memo can't be given a link.");
            case Checked.NotChecked:
                throw new UserException("A link can't be made right now. Try again in a moment.");
        }

        if (!await SetSharedAsync(id, userId, true))
        {
            throw new UserException("This memo is gone.");
        }

        Shared(id, true);
        await LoadMemosAsync(userId);
    }

    private async Task UnshareAsync(string id)
    {
        var userId = ReactiveScope.UserId;
        await SetSharedAsync(id, userId, false);
        Shared(id, false);
        await LoadMemosAsync(userId);
    }

    private void Shared(string id, bool isShared)
    {
        lock (_gate)
        {
            if (_table.Value.MemoId == id)
            {
                Show(v => v with { IsShared = isShared });
            }
        }

        foreach (var client in app.Clients)
        {
            if (_memoPage.ValueFor(client.SessionId) is { IsMine: true } page && page.Id == id)
            {
                _memoPage.SetFor(client.SessionId, page with { IsShared = isShared });
            }
        }
    }

    private async Task OpenMemoAsync(string id) => await OpenMemoPageAsync(ReactiveScope.ClientId, ReactiveScope.UserId, id);

    private async Task DeleteOneAsync(string id)
    {
        var userId = ReactiveScope.UserId;
        await DeleteMemoAsync(id, userId);
        Gone(id);
        await LoadMemosAsync(userId);
    }

    /// <summary>A memo has been deleted, so no page of its owner goes on showing it.</summary>
    private void Gone(string? id)
    {
        lock (_gate)
        {
            if (Now == Stage.Memo && (id == null || _table.Value.MemoId == id))
            {
                Clear();
            }
        }

        foreach (var client in app.Clients)
        {
            if (_memoPage.ValueFor(client.SessionId) is { IsMine: true } page && (id == null || page.Id == id))
            {
                _memoPage.SetFor(client.SessionId, client.Parameters.Memo is { Length: > 0 } ? new MemoPage(true, page.Id, null, false, false, false) : null);
            }
        }
    }

    private async Task DeleteMineAsync()
    {
        _isAbout.Value = false;
        await ForgetAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows with the person's id. A debate that is still running would write a memo for them again.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetAsync(args.UserId);

    private async Task ForgetAsync(string userId)
    {
        var at = DateTimeOffset.UtcNow;
        await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId, at));

        // The person's own instance is the only one that has anything of theirs in memory. The mark in the database keeps every other from writing
        if (userId != UserId)
        {
            return;
        }

        lock (_gate)
        {
            Clear();
        }

        Gone(null);
        _memos.Value = [];
    }
}
