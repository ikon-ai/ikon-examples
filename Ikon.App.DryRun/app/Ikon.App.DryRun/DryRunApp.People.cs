/// <summary>A person's saved rehearsals, their links, and how a person is forgotten.</summary>
public partial class DryRunApp
{
    /// <summary>The debrief that a page was opened to read, or that its owner opened from their list. IsLoaded is false while it is being read, so that the page can tell this from one that is gone.</summary>
    private sealed record Opened(bool IsLoaded, string? Id, DebriefView? View, bool IsFailed);

    // Drawn only for the client whose page it is. No client can ask for it by name: it holds a transcript
    [ServerOnly]
    private readonly ClientReactive<Opened?> _page = new(null);

    // The visitor has not signed in, so what they keep is tied to this browser
    private readonly ClientReactive<bool> _isGuest = new(false);

    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId);

    // The platform reports an erased account to the instance that belongs to nobody, and the person's own instance is another one
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Card>> _list = new([]);

    private async Task OpenPageAsync(int client, string userId, string id)
    {
        // What cannot be an id is not looked up, and its page says that the debrief is gone
        if (!Stored.MayBeId(id))
        {
            _page.SetFor(client, new Opened(true, null, null, false));
            return;
        }

        _page.SetFor(client, new Opened(false, id, null, false));

        try
        {
            var found = await ReadAsync(id, userId).WaitAsync(LongestRead);
            var view = found is { } row && Scenes.Of(row.Kept.Scene) is { } scene ? ViewOf(id, row.Kept, scene, row.IsMine, row.IsShared) : null;

            // The page may have been closed while the database was slow, or may have opened another debrief since
            if (app.Clients[client] != null && IsOpening(client, id))
            {
                _page.SetFor(client, new Opened(true, id, view, false));
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Rehearsal {Short(id)} could not be read for user {userId}: {e.GetType().Name}");

            if (app.Clients[client] != null && IsOpening(client, id))
            {
                _page.SetFor(client, new Opened(true, id, null, true));
            }
        }
    }

    /// <summary>Whether the page still waits for this debrief. A slow read must not replace one that was opened after it.</summary>
    private bool IsOpening(int client, string id) => _page.ValueFor(client) is { IsLoaded: false } page && page.Id == id;

    private async Task LoadListAsync(string userId)
    {
        if (userId != UserId)
        {
            return;
        }

        try
        {
            _list.Value = await ReadListAsync(userId).WaitAsync(LongestRead);
        }
        catch (Exception e)
        {
            // The room works without the list. It is read again after the next rehearsal
            Log.Instance.Warning($"The rehearsals of user {userId} could not be listed: {e.GetType().Name}");
        }
    }

    private async Task OpenSavedAsync(string id)
    {
        _isList.Value = false;
        await OpenPageAsync(ReactiveScope.ClientId, ReactiveScope.UserId, id);
    }

    private async Task OpenSampleAsync() => _page.Value = new Opened(true, null, SampleDebrief, false);

    /// <summary>
    /// "Try again" in a debrief. Nothing is lost by it: a new rehearsal begins at the moment before that line of a saved one, with the other side's mind as it was then,
    /// and the saved one stays as it is. The new one is one of the day's rehearsals, and its forty turns include those of the lines it takes over.
    /// </summary>
    /// <param name="startMs">When the line began, so that a press on a page that shows something older than the row does nothing.</param>
    /// <returns>False when nothing was started.</returns>
    private async Task<bool> ResumeAsync(string id, int line, int startMs)
    {
        var userId = ReactiveScope.UserId;
        int room;

        lock (_gate)
        {
            if (Now is Stage.Live or Stage.Wrapping)
            {
                throw new UserException("A rehearsal is going on. End it first.");
            }

            if (_isStarting)
            {
                return false;
            }

            _isStarting = true;
            room = _number;
        }

        try
        {
            (Kept Kept, bool IsShared, bool IsMine)? found;

            try
            {
                found = await ReadAsync(id, userId).WaitAsync(LongestRead);
            }
            catch (Exception e)
            {
                Log.Instance.Error($"Rehearsal {Short(id)} could not be read for user {userId}: {e.GetType().Name}");
                throw new UserException("That rehearsal can't be opened right now. Try again in a moment.");
            }

            if (found is not { IsMine: true } row || Scenes.Of(row.Kept.Scene) is not { } scene || row.Kept.Take.BackTo(line) is not { } back || row.Kept.Take.MsAt(line) != startMs)
            {
                throw new UserException("That moment can't be tried again.");
            }

            // The other side has spoken this often in the lines that the new rehearsal takes over, and they count towards its forty
            var turns = back.Lines.Count(l => l.Who == Who.Them);

            if (turns >= DailyLimit.MostTurns)
            {
                throw new UserException("That moment comes after all the turns a rehearsal has. Try an earlier one, or start a new rehearsal.");
            }

            if (await WhyNotAsync(userId, Costly.Rehearsal) is { } reason)
            {
                throw new UserException(reason);
            }

            lock (_gate)
            {
                // The room has changed while the row was read: the person deleted their data, or another page started something
                if (_number != room || Now is Stage.Live or Stage.Wrapping)
                {
                    return false;
                }

                var number = PutOn(scene, back, row.Kept.Intro, ClockAt(row.Kept.Take.MsAt(line)), turns, id);
                _room.Value = _room.Value with { Notice = "This is a new rehearsal from that moment. The earlier one stays in your list as it was." };
                WatchAsync(number).ObserveInBackground();
            }

            Log.Instance.Info($"User {userId} began a rehearsal of the scene {scene.Key} at a moment of an earlier one");
        }
        finally
        {
            lock (_gate)
            {
                _isStarting = false;
            }
        }

        foreach (var client in app.Clients.Where(c => c.Parameters.Debrief is not { Length: > 0 }))
        {
            _page.SetFor(client.SessionId, null);
        }

        return true;
    }

    /// <summary>
    /// Gives a debrief a link, after a safety model has read all of it. One that could not be checked gets none. A saved rehearsal never changes,
    /// so the text that gets the link is the text that was checked.
    /// </summary>
    private async Task ShareAsync(string id)
    {
        var userId = ReactiveScope.UserId;

        if (await WhyNotAsync(userId, Costly.Share) is { } reason)
        {
            throw new UserException(reason);
        }

        (Kept Kept, bool IsShared, bool IsMine)? found;

        try
        {
            found = await ReadAsync(id, userId).WaitAsync(LongestRead);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Rehearsal {Short(id)} could not be read for user {userId}: {e.GetType().Name}");
            throw new UserException("A link can't be made right now. Try again in a moment.");
        }

        if (found is not { IsMine: true } row)
        {
            throw new UserException("This debrief is gone.");
        }

        if (await WhyNotAsync(userId, Costly.Check) is { } limit)
        {
            throw new UserException(limit);
        }

        // Everything a reader of the link would see: what the person wrote and said, what the other side said, and the comments
        var everything = string.Join("\n", row.Kept.Take.Lines.Select(l => l.Text).Concat(row.Kept.Comments.Select(c => c.Text)).Append(row.Kept.Intro).Where(t => t.Length > 0));

        switch (await CheckAsync(everything))
        {
            case Checked.Refused:
                throw new UserException("This debrief can't be given a link.");
            case Checked.NotChecked:
                throw new UserException("A link can't be made right now. Try again in a moment.");
        }

        if (!await SetSharedAsync(id, userId, true))
        {
            throw new UserException("This debrief is gone.");
        }

        Shared(id, true);
        await LoadListAsync(userId);
    }

    private async Task UnshareAsync(string id)
    {
        var userId = ReactiveScope.UserId;
        await SetSharedAsync(id, userId, false);
        Shared(id, false);
        await LoadListAsync(userId);
    }

    private void Shared(string id, bool isShared)
    {
        lock (_gate)
        {
            if (_room.Value.Debrief is { } debrief && debrief.Id == id)
            {
                _room.Value = _room.Value with { Debrief = debrief with { IsShared = isShared } };
            }
        }

        foreach (var client in app.Clients)
        {
            if (_page.ValueFor(client.SessionId) is { View.IsMine: true } page && page.Id == id)
            {
                _page.SetFor(client.SessionId, page with { View = page.View with { IsShared = isShared } });
            }
        }
    }

    private async Task DeleteOneAsync(string id)
    {
        var userId = ReactiveScope.UserId;
        await DeleteRowAsync(id, userId);
        Gone(id);
        await LoadListAsync(userId);
    }

    /// <summary>A rehearsal has been deleted, so no page of its owner goes on showing it.</summary>
    private void Gone(string? id)
    {
        lock (_gate)
        {
            if (Now == Stage.Debrief && (id == null || _room.Value.Debrief?.Id == id))
            {
                Clear(null);
            }
        }

        foreach (var client in app.Clients)
        {
            if (_page.ValueFor(client.SessionId) is { View.IsMine: true } page && (id == null || page.Id == id))
            {
                _page.SetFor(client.SessionId, client.Parameters.Debrief is { Length: > 0 } ? new Opened(true, page.Id, null, false) : null);
            }
        }
    }

    private async Task DeleteMineAsync()
    {
        _isAbout.Value = false;
        await ForgetAsync(ReactiveScope.UserId);
    }

    /// <summary>
    /// The platform has deleted the rows with the person's id. It runs this in the instance that belongs to nobody, so the person's own instance, which may still
    /// show a debrief or run a rehearsal, is told by a signal.
    /// </summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetAsync(args.UserId);

    private async Task ForgetAsync(string userId)
    {
        // This instance first, because the rest takes a moment
        ForgetHere(userId);
        var at = DateTimeOffset.UtcNow;

        try
        {
            await _keeping.ForgetAsync(userId, at, () => DeletePersonAsync(userId, at));
        }
        finally
        {
            // The person's other instances are told also when the rows could not be deleted
            await SomebodyForgotten.PublishAsync(new Forgotten(userId));
        }
    }

    /// <summary>Everything of the person that this instance has in memory goes: a rehearsal that is going on ends without being kept, and no page goes on showing a debrief of theirs.</summary>
    private void ForgetHere(string userId)
    {
        if (userId != UserId || userId.Length == 0)
        {
            return;
        }

        lock (_gate)
        {
            Clear(null);
        }

        Gone(null);
        _list.Value = [];
    }

    /// <summary>The instance was cut off for a moment and may have missed that its person deleted their data, so it asks the database.</summary>
    private async Task CheckForgottenAsync()
    {
        var userId = UserId;

        if (userId.Length == 0)
        {
            return;
        }

        try
        {
            if (await IsForgottenAsync(userId, _started).WaitAsync(LongestRead))
            {
                ForgetHere(userId);
            }
        }
        catch (Exception e)
        {
            // Nothing of theirs can be saved anyway: the statement that saves checks the same mark
            Log.Instance.Warning($"Whether user {userId} deleted their data could not be read: {e.GetType().Name}");
        }
    }

    // When this instance started. A deletion from before that left nothing in its memory
    private readonly DateTimeOffset _started = DateTimeOffset.UtcNow;
}
