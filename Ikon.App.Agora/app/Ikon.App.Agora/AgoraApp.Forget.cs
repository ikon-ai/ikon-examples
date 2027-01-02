using Npgsql;

// How things are deleted: a person deletes their data, the person who opened a room deletes the room, and rooms that
// nobody used for 90 days are deleted every night.
//
// A room that is open holds its messages and made things in memory and saves them again when they change. So a
// deletion first writes down when the person deleted (agora_erased, which every save looks at), then deletes the
// rows, and then tells the open rooms, which drop what they hold of that person and start the AI's memory afresh.
// Whatever was still being checked for that person then (a message, a name, an answer, a version) began before the
// deletion, and is dropped when its check ends: in memory by IsGoneHere, in the database by the statement that saves it.
public partial class AgoraApp
{
    // Every open room hears it and looks up who deleted their data
    private static readonly GlobalSignal SomebodyDeleted = new();

    // Where names were kept before agora_names: the platform's table for a PersistentGlobalUserReactive. A name moves
    // to agora_names the next time its person joins a room, so what is left here belongs to people who did not return.
    private const string OldNamesTable = "ikon_global_reactive_storage";

    // Set while the AI's memory is cleared, which must not end the work that is running
    private int _clearingMemory;

    // Counts the times the AI's memory was cleared, so an answer from before the last time is not shown
    private int _voiceEpoch;

    // When each person in this room last deleted their data, so the same deletion is not applied twice
    private readonly ConcurrentDictionary<string, DateTimeOffset> _forgotten = new();

    private sealed record ErasedRow(string Who, DateTime At);

    /// <summary>"Delete my data": the person's messages in every room, what the AI said to them, the things made at their request and their name. It works without an account too.</summary>
    private async Task ForgetMeAsync()
    {
        OnlyHumansAct.Require("delete data");
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        await ForgetAsync(userId);
        _name.ClearFor(userId);
        await app.EraseUserStateAsync(userId);
        _draft.SetFor(client, "");
        _pending.SetFor(client, []);
        _panel.SetFor(client, Panel.None);
        _note.SetFor(client, "Your messages, the things made for you and your name are deleted.");
    }

    /// <summary>The platform deletes the person's rows and their name when their account is deleted. This does the same as "Delete my data", so the open rooms drop them too.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => ForgetAsync(args.UserId);

    private async Task ForgetAsync(string userId)
    {
        await using (var db = await OpenAsync())
        {
            // The time of the deletion is saved first and on its own, because every save checks it. From here on no save writes back what the person said before
            await db.ExecuteAsync("""
                INSERT INTO agora_erased (who, at) VALUES (@who, @at)
                ON CONFLICT (who) DO UPDATE SET at = GREATEST(agora_erased.at, EXCLUDED.at)
                """, new { who = WhoTag(userId), at = DateTime.UtcNow });
            // The day's count stays, because otherwise a person could start the daily limit again by deleting their data. A room they opened stays for the others, and nobody can delete it any more.
            await db.ExecuteAsync("""
                DELETE FROM agora_lines WHERE user_id = @userId;
                DELETE FROM agora_versions WHERE item_id IN (SELECT id FROM agora_items WHERE user_id = @userId);
                DELETE FROM agora_items WHERE user_id = @userId;
                DELETE FROM agora_names WHERE user_id = @userId;
                UPDATE agora_rooms SET opened_by = NULL WHERE opened_by = @userId;
                """, new { userId });
        }

        await SomebodyDeleted.PublishAsync();
        await ForgetHereAsync();
    }

    /// <summary>Removes the messages and things of people who deleted their data from this room's memory, so that nobody sees them and no later save writes them again.</summary>
    private async Task ForgetHereAsync()
    {
        if (!InRoom || !_saving)
        {
            return;
        }

        await _saveGate.WaitAsync();

        try
        {
            var people = Said.Lines.Select(l => l.UserId ?? l.About)
                .Concat(_documents.Select(d => d.UserId))
                .Concat(_waiting.Select(w => w.UserId))
                .Concat(_people.Keys)
                .OfType<string>().Distinct().ToDictionary(WhoTag);

            if (people.Count == 0)
            {
                return;
            }

            IEnumerable<ErasedRow> erased;

            await using (var db = await OpenAsync())
            {
                erased = await db.QueryAsync<ErasedRow>("SELECT who AS Who, at AS At FROM agora_erased WHERE who = ANY(@tags)", new { tags = people.Keys.ToArray() });
            }

            var isChanged = false;

            foreach (var row in erased)
            {
                var userId = people[row.Who];
                var at = new DateTimeOffset(DateTime.SpecifyKind(row.At, DateTimeKind.Utc));

                if (_forgotten.TryGetValue(userId, out var done) && done >= at)
                {
                    continue;
                }

                _forgotten[userId] = at;
                isChanged |= Drop(userId, at);
            }

            if (isChanged)
            {
                await StartVoiceAfreshAsync();
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

    /// <summary>Whether something of a person's that began at a time is dropped here, because they deleted their data since.</summary>
    private bool IsGoneHere(string? userId, DateTimeOffset began) =>
        userId is not null && Forgetting.Drops(began, _forgotten.TryGetValue(userId, out var at) ? at : null);

    // The caller holds _saveGate.
    private bool Drop(string userId, DateTimeOffset at)
    {
        var lines = Said.Remove(l => Forgetting.Takes(l, userId, at));
        var made = _documents.Where(d => Forgetting.Takes(d, userId, at)).ToList();

        foreach (var line in lines)
        {
            _savedLines.Remove(line.Seq);
        }

        foreach (var thing in made)
        {
            if (thing.WorkId is { } work)
            {
                StopWork(work);
            }

            _documents.RemoveAll(d => d.Id == thing.Id);
            _drafts.Remove(thing.Id);
            _savedDocuments.Remove(thing.Id);
            _savedVersions.Remove(thing.Id);

            lock (_made)
            {
                _made.RemoveAll(m => m.Id == thing.Id);
            }
        }

        _waiting.RemoveAll(w => w.UserId == userId && w.At <= at);
        _fitNames.TryRemove(userId, out _);

        if (_people.ContainsKey(userId))
        {
            if (_here.Values.Contains(userId))
            {
                _people[userId] = GuestName();
            }
            else
            {
                _people.Remove(userId);
            }
        }

        return lines.Count > 0 || made.Count > 0;
    }

    // The AI remembers what it was told. After a deletion it starts with no memory and reads the lines that are left.
    // The work that is running goes on: it belongs to other people, and the deleted person's own was stopped by Drop.
    // An answer the AI was giving is cut off, so the room says that it did not answer.
    private async Task StartVoiceAfreshAsync()
    {
        Interlocked.Increment(ref _voiceEpoch);

        if (_voice is { } voice)
        {
            var wasAnswering = voice.Working.Value;
            // Clearing the memory fires every work's stop signal, which StartOwnWork does not pass on meanwhile
            Interlocked.Exchange(ref _clearingMemory, 1);

            try
            {
                await voice.ResetAsync();
            }
            finally
            {
                Interlocked.Exchange(ref _clearingMemory, 0);
            }

            _unanswered.Value = wasAnswering;
        }

        _earlier = Earlier();
        _read.Clear();
        _lastReadings.Clear();
        _answeredThrough = Said.Head;
    }

    // For words the AI was handed just before their person's deletion was known here
    private async Task ForgetWhatVoiceHeardAsync()
    {
        await _saveGate.WaitAsync();

        try
        {
            await StartVoiceAfreshAsync();
        }
        finally
        {
            _saveGate.Release();
        }
    }

    /// <returns>Why the person can't delete this room, or null.</returns>
    private string? WhyNotDeleteRoom(string? userId) =>
        userId is not null && _opener.Value == userId ? null : "Only the person who opened the room can delete it.";

    /// <summary>Deletes everything said and made in this room, for everybody. Its link then opens an empty room.</summary>
    private async Task DeleteRoomAsync()
    {
        OnlyHumansAct.Require("delete a room");
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (WhyNotDeleteRoom(userId) is { } why)
        {
            throw new UserException(why);
        }

        await _saveGate.WaitAsync();

        try
        {
            // The rows first: when the database fails, the room is still whole and the person can try again. While
            // the gate is held nothing is saved, and afterwards there is nothing left to save.
            await using (var db = await OpenAsync())
            {
                await db.ExecuteAsync("""
                    DELETE FROM agora_versions WHERE item_id IN (SELECT id FROM agora_items WHERE room = @room);
                    DELETE FROM agora_items WHERE room = @room;
                    DELETE FROM agora_lines WHERE room = @room;
                    DELETE FROM agora_rooms WHERE room = @room;
                    """, new { room = RoomKey });
            }

            StopAllWork();
            Said.Remove(_ => true);
            _documents.RemoveAll(_ => true);
            _waiting.RemoveAll(_ => true);

            foreach (var draft in _drafts.Keys.ToList())
            {
                _drafts.Remove(draft);
            }

            _savedLines.Clear();
            _savedDocuments.Clear();
            _savedVersions.Clear();

            lock (_made)
            {
                _made.Clear();
            }

            _opener.Value = null;
            Interlocked.Exchange(ref _claimed, 0);
            await StartVoiceAfreshAsync();
            _unanswered.Value = false;
        }
        finally
        {
            _saveGate.Release();
        }

        Log.Instance.Info($"Agora room {RoomTag} was deleted by the person who opened it");
        _panel.SetFor(client, Panel.None);
        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { }));
    }

    /// <summary>Deletes the rooms that nobody used for 90 days, with everything said and made in them, and the names of people who joined no room for as long.</summary>
    [Scheduled(Daily = "03:25", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var before = DateTime.UtcNow - Forgetting.KeptUnused;
        int rooms;
        int names;

        await using (var transaction = await db.BeginTransactionAsync())
        {
            // Older rooms have no row that says when they were last used, so their 90 days start today
            await db.ExecuteAsync("""
                INSERT INTO agora_rooms (room, claimed)
                SELECT room, true FROM (SELECT room FROM agora_lines UNION SELECT room FROM agora_items) held
                ON CONFLICT (room) DO NOTHING;
                DELETE FROM agora_versions WHERE item_id IN (SELECT i.id FROM agora_items i JOIN agora_rooms r ON r.room = i.room WHERE r.used_at < @before);
                DELETE FROM agora_items WHERE room IN (SELECT room FROM agora_rooms WHERE used_at < @before);
                DELETE FROM agora_lines WHERE room IN (SELECT room FROM agora_rooms WHERE used_at < @before);
                DELETE FROM agora_versions v WHERE NOT EXISTS (SELECT 1 FROM agora_items i WHERE i.id = v.item_id);
                DELETE FROM agora_use WHERE day < current_date - 1;
                DELETE FROM agora_erased WHERE at < @before;
                """, new { before }, transaction);
            names = await db.ExecuteAsync("DELETE FROM agora_names WHERE used_at < @before", new { before }, transaction);
            rooms = await db.ExecuteAsync("DELETE FROM agora_rooms WHERE used_at < @before", new { before }, transaction);
            await transaction.CommitAsync();
        }

        try
        {
            // A name here was last written when it was given, and a person who joins a room has theirs moved out
            names += await db.ExecuteAsync($"DELETE FROM {OldNamesTable} WHERE updated_at < @before AND scope_key LIKE '%:user:%'", new { before });
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            // No name was ever kept the old way, so there is nothing to delete
        }

        if (rooms > 0 || names > 0)
        {
            Log.Instance.Info($"The nightly clean-up deleted {rooms} rooms unused for {Forgetting.KeptUnused.TotalDays:0} days and {names} names of people who joined no room for as long");
        }
    }
}
