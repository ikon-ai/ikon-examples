using Npgsql;

/// <summary>
/// What is kept of a person, in one row: their bookings, what the desk remembers of them and what they have used today.
/// It is a table, and not state of the person's own instance, so that a job can delete the rows of people who stopped coming.
/// </summary>
public partial class FrontDeskApp
{
    // Where the platform keeps per-user values, among them the guests from before they had a table
    private const string StateTable = "ikon_reactive_storage";

    private sealed record Row(string? Guest, int Day, int CallMinutes, int Forgotten);

    [ServerOnly]
    private readonly Reactive<Guest> _me = new(Guest.New);

    [ServerOnly]
    private readonly Reactive<Allowance> _used = new(new Allowance(default));

    private readonly SemaphoreSlim _row = new(1, 1);
    private readonly Lock _openLock = new();
    private Task? _opened;
    private volatile bool _hasTable;

    // The person's deletions as this instance has seen them. What a call began before one changes nothing after it
    private readonly Deletions _deletions = new();

    // The person's deletions as their row counts them. Every save names the count it knows, so a save from before a deletion writes
    // nothing, whichever instance the deletion was made on
    private volatile int _forgotten;

    private static DateOnly UtcToday => DateOnly.FromDateTime(DateTime.UtcNow);

    private Guest Me => _me.Value;

    /// <summary>Reads the person's row once for the instance. A read that failed is tried again by whoever needs the row next.</summary>
    private Task OpenAsync()
    {
        lock (_openLock)
        {
            return _opened is { IsFaulted: false } ? _opened : _opened = LoadAsync(UserId);
        }
    }

    private async Task LoadAsync(string userId)
    {
        await _guest.LoadForAsync(userId);
        await using var db = await ConnectAsync();
        var row = await db.QuerySingleAsync<Row>("""
            INSERT INTO frontdesk_guest (user_id) VALUES (@userId)
            ON CONFLICT (user_id) DO UPDATE SET used_at = now()
            RETURNING guest::text AS Guest, day AS Day, call_minutes AS CallMinutes, forgotten AS Forgotten
            """, new { userId });
        var kept = row.Guest == null ? null : JsonSerializer.Deserialize<Guest>(row.Guest);
        var before = _guest.ValueFor(userId);
        var guest = Keeping.Fresh(kept is null || kept.IsNew ? before : kept, _hotel.Today);

        if (guest != kept)
        {
            await SaveAsync(db, userId, guest, row.Forgotten);
        }

        if (!before.IsNew)
        {
            _guest.SetFor(userId, Guest.New);
        }

        _forgotten = row.Forgotten;
        _used.Value = new Allowance(DateOnly.FromDayNumber(row.Day), row.CallMinutes).On(UtcToday);
        Change(_ => guest);
        _hotel.Load(guest.Bookings);
    }

    /// <summary>
    /// Takes one minute of a call from the person's day, or says why not. The count is saved before the minute is given, so what
    /// could not be counted is not used.
    /// </summary>
    private async Task<string?> UseMinuteAsync()
    {
        try
        {
            await OpenAsync();
            await _row.WaitAsync();

            try
            {
                var now = _used.Value.On(UtcToday);

                if (now.WhyNotCall is { } reason)
                {
                    _used.Value = now;
                    return reason;
                }

                now = now.WithMinute();
                await using var db = await ConnectAsync();
                await db.ExecuteAsync("UPDATE frontdesk_guest SET day = @day, call_minutes = @CallMinutes, used_at = now() WHERE user_id = @UserId", new { day = now.Day.DayNumber, now.CallMinutes, UserId });
                _used.Value = now;
                return null;
            }
            finally
            {
                _row.Release();
            }
        }
        catch (Exception e)
        {
            // When the count can't be saved, nobody is answered. Otherwise there would be no limit while the database is down
            Log.Instance.Warning($"Counting what user {UserId} used failed, so their call was not taken: {e.GetType().Name}");
            return "The reception can't be reached right now. Try again in a moment.";
        }
    }

    /// <summary>Changes what is kept of the person. The page has it at once when the row has been read, and the row a moment later.</summary>
    private void Keep(Func<Guest, Guest> change)
    {
        var opened = OpenAsync();
        var isChanged = opened.IsCompletedSuccessfully;

        if (isChanged)
        {
            Change(change);
        }

        Task.Run(async () =>
        {
            try
            {
                if (!isChanged)
                {
                    // The row is still being read, and what is read would undo a change made before it
                    await opened;
                    Change(change);
                }

                await _row.WaitAsync();

                try
                {
                    // The newest state, so that two changes can't be written in the wrong order
                    await using var db = await ConnectAsync();
                    await SaveAsync(db, UserId, _me.Value, _forgotten);
                }
                finally
                {
                    _row.Release();
                }
            }
            catch (Exception e)
            {
                // The page goes on with what it has. The next change writes this one too
                Log.Instance.Warning($"Saving what is kept of user {UserId} failed: {e.GetType().Name}");
            }
        }).ObserveInBackground();
    }

    private void Change(Func<Guest, Guest> change)
    {
        lock (_openLock)
        {
            _me.Value = change(_me.Value);
        }
    }

    // Only an existing row is written, so a note that comes late doesn't bring back somebody whose account was deleted. And only a
    // row that has had no deletion since, so it doesn't bring back what the person deleted
    private static Task SaveAsync(DbConnection db, string userId, Guest guest, int forgotten) =>
        db.ExecuteAsync("UPDATE frontdesk_guest SET guest = @guest::jsonb WHERE user_id = @userId AND forgotten = @forgotten", new { userId, forgotten, guest = JsonSerializer.Serialize(guest) });

    /// <summary>
    /// "Start over" and "Delete my data": the bookings, the name and the notes go. The language of the call stays, and so does what
    /// the person used today, or deleting would give them a new day.
    /// </summary>
    private async Task DeleteMineAsync()
    {
        OnlyHumansAct.Require("delete data");

        if (_talk != null)
        {
            throw new UserException("Hang up first.");
        }

        // A row that is still being read would put the old bookings back when it arrives
        await OpenAsync();
        await _row.WaitAsync();

        try
        {
            var left = Keeping.Emptied(Me);
            _forgotten = await ForgetAsync(UserId, left);
            _guest.SetFor(UserId, Guest.New);
            _deletions.Add(() =>
            {
                _hotel.Load([]);
                Change(_ => left);
            });
        }
        finally
        {
            _row.Release();
        }

        _captions.Value = [];
        _night.Value = null;
        _isAbout.Value = false;
    }

    /// <summary>Empties the person's row and counts the deletion in it. Returns the count, which later saves must name.</summary>
    private async Task<int> ForgetAsync(string userId, Guest? left)
    {
        await using var db = await ConnectAsync();
        return await db.ExecuteScalarAsync<int>(
            "UPDATE frontdesk_guest SET guest = @guest::jsonb, forgotten = forgotten + 1 WHERE user_id = @userId RETURNING forgotten",
            new { userId, guest = left == null ? null : JsonSerializer.Serialize(left) });
    }

    /// <summary>The platform deletes the person's row and their saved state itself. This removes the bookings and notes at once, with the code of the button.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => ForgetAsync(args.UserId, null);

    /// <summary>
    /// Deletes what is kept of people who have not opened the page for 90 days: their rows, and what was saved of a guest before the
    /// table, which is otherwise deleted only when that guest comes back.
    /// </summary>
    [Scheduled(Daily = "03:55", TimeZone = "UTC")]
    internal async Task ForgetOldAsync()
    {
        await using var db = await ConnectAsync();
        var rows = await db.ExecuteAsync("DELETE FROM frontdesk_guest WHERE used_at < now() - @days * interval '1 day'", new { days = Limits.DaysKept });
        var states = 0;

        try
        {
            // The app keeps nothing else for one person there, so every such row is a guest from before the table
            states = await db.ExecuteAsync($"DELETE FROM {StateTable} WHERE updated_at < now() - @days * interval '1 day' AND scope_key LIKE '%:user:%'", new { days = Limits.DaysKept });
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            // Nothing was ever saved there, so there is nothing to delete
        }

        if (rows + states > 0)
        {
            Log.Instance.Info($"What was kept of people who did not come for {Limits.DaysKept} days was deleted: {rows} rows and {states} saved states");
        }
    }

    private async Task<DbConnection> ConnectAsync()
    {
        var db = await app.DatabaseAsync();
        await db.OpenAsync();

        if (!_hasTable)
        {
            await db.ExecuteAsync("""
                CREATE TABLE IF NOT EXISTS frontdesk_guest (
                    user_id text PRIMARY KEY, guest jsonb, day integer NOT NULL DEFAULT 0, call_minutes integer NOT NULL DEFAULT 0,
                    used_at timestamptz NOT NULL DEFAULT now(), forgotten integer NOT NULL DEFAULT 0);
                ALTER TABLE frontdesk_guest ADD COLUMN IF NOT EXISTS forgotten integer NOT NULL DEFAULT 0;
                """);
            _hasTable = true;
        }

        return db;
    }
}
