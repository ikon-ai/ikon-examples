using Npgsql;

/// <summary>
/// What is kept of a person, in one row: the notes of their closed cases and what they have used today.
/// It is a table, and not state of the person's own instance, so that a job can delete the rows of people who stopped coming.
/// </summary>
public partial class AlongsideApp
{
    // Where the platform keeps per-user values, among them the notes from before they had a table
    private const string StateTable = "ikon_reactive_storage";

    private sealed record Row(string Notes, int Day, int CallMinutes, int Answers, int Forgotten);

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<CaseNote>> _notes = new([]);

    [ServerOnly]
    private readonly Reactive<Allowance> _used = new(new Allowance(default));

    private readonly SemaphoreSlim _row = new(1, 1);
    private readonly Lock _openLock = new();
    private Task? _opened;
    private volatile bool _hasTable;

    // The person's deletions as this instance has seen them. An answer or a turn of a call that began before one keeps no note after it
    private readonly Deletions _deletions = new();

    // The person's deletions as their row counts them. Every save names the count it knows, so a save from before a deletion writes
    // nothing, whichever instance the deletion was made on
    private volatile int _forgotten;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private IReadOnlyList<CaseNote> Past => _notes.Value;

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
        await _past.LoadForAsync(userId);
        await using var db = await ConnectAsync();
        var row = await db.QuerySingleAsync<Row>("""
            INSERT INTO alongside_person (user_id) VALUES (@userId)
            ON CONFLICT (user_id) DO UPDATE SET used_at = now()
            RETURNING notes::text AS Notes, day AS Day, call_minutes AS CallMinutes, answers AS Answers, forgotten AS Forgotten
            """, new { userId });
        var kept = JsonSerializer.Deserialize<List<CaseNote>>(row.Notes) ?? [];
        IReadOnlyList<CaseNote> notes = Notes.Fresh([.. _past.ValueFor(userId), .. kept], Today);

        if (notes.Count != kept.Count || _past.ValueFor(userId).Count > 0)
        {
            await SaveNotesAsync(db, userId, notes, row.Forgotten);
            _past.SetFor(userId, []);
        }

        _forgotten = row.Forgotten;
        _notes.Value = notes;
        _used.Value = new Allowance(DateOnly.FromDayNumber(row.Day), row.CallMinutes, row.Answers).On(Today);
    }

    /// <summary>
    /// Takes one minute or one answer from the person's day, or says why not. The count is saved before the answer is given, so
    /// what could not be counted is not used.
    /// </summary>
    private async Task<string?> UseAsync(Func<Allowance, string?> whyNot, Func<Allowance, Allowance> use)
    {
        try
        {
            await OpenAsync();
            await _row.WaitAsync();

            try
            {
                var now = _used.Value.On(Today);

                if (whyNot(now) is { } reason)
                {
                    _used.Value = now;
                    return reason;
                }

                now = use(now);
                await using var db = await ConnectAsync();
                await db.ExecuteAsync("UPDATE alongside_person SET day = @day, call_minutes = @CallMinutes, answers = @Answers, used_at = now() WHERE user_id = @UserId", new { day = now.Day.DayNumber, now.CallMinutes, now.Answers, UserId });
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
            Log.Instance.Warning($"Counting what user {UserId} used failed, so they were not answered: {e.GetType().Name}");
            return $"{Support.Name} can't be reached right now. Try again in a moment.";
        }
    }

    /// <summary>
    /// Keeps the note of a closed case, unless the person has deleted their data since the answer that closed it began.
    /// <paramref name="began"/> is the count of deletions then.
    /// </summary>
    private void Keep(CaseNote note, int began)
    {
        Task.Run(async () =>
        {
            try
            {
                await OpenAsync();
                await _row.WaitAsync();

                try
                {
                    var notes = Notes.With(Notes.Fresh(_notes.Value, Today), note);

                    // A deletion holds the row while it counts itself, so none can come between this and the save
                    if (!_deletions.IfNoneSince(began, () => _notes.Value = notes))
                    {
                        return;
                    }

                    await using var db = await ConnectAsync();
                    await SaveNotesAsync(db, UserId, notes, _forgotten);
                }
                finally
                {
                    _row.Release();
                }
            }
            catch (Exception e)
            {
                // The case is closed all the same. The agent only doesn't know of it the next time
                Log.Instance.Warning($"Keeping the note of a case failed for user {UserId}: {e.GetType().Name}");
            }
        }).ObserveInBackground();
    }

    // Only an existing row is written, so a note that comes late doesn't bring back somebody whose account was deleted. And only a
    // row that has had no deletion since, so it doesn't bring back what the person deleted
    private static Task SaveNotesAsync(DbConnection db, string userId, IReadOnlyList<CaseNote> notes, int forgotten) =>
        db.ExecuteAsync("UPDATE alongside_person SET notes = @notes::jsonb WHERE user_id = @userId AND forgotten = @forgotten", new { userId, forgotten, notes = JsonSerializer.Serialize(notes) });

    /// <summary>
    /// "Delete my data": deletes the notes and the conversation on the page. What the person used today stays, because otherwise
    /// they could start the daily limit again.
    /// </summary>
    private async Task DeleteMineAsync()
    {
        OnlyHumansAct.Require("delete data");

        // A row that is still being read would put the old notes back when it arrives
        await OpenAsync();
        await _row.WaitAsync();

        try
        {
            _forgotten = await ForgetAsync(UserId);
            _past.SetFor(UserId, []);

            // The new case begins with the count, so that every answer of the old one is from before the deletion
            _deletions.Add(() =>
            {
                _notes.Value = [];
                Begin(Trouble.Stone);
            });
        }
        finally
        {
            _row.Release();
        }

        _isAbout.Value = false;
    }

    /// <summary>Empties the person's notes and counts the deletion in their row. Returns the count, which later saves must name.</summary>
    private async Task<int> ForgetAsync(string userId)
    {
        await using var db = await ConnectAsync();
        return await db.ExecuteScalarAsync<int>("UPDATE alongside_person SET notes = '[]', forgotten = forgotten + 1 WHERE user_id = @userId RETURNING forgotten", new { userId });
    }

    /// <summary>The platform deletes the person's row and their saved state itself. This removes the notes at once, with the code of the button.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => ForgetAsync(args.UserId);

    /// <summary>
    /// Deletes what is kept of people who have not opened the page for 90 days: their rows, and the notes that were saved before the
    /// table, which are otherwise deleted only when their person comes back.
    /// </summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    internal async Task ForgetOldAsync()
    {
        await using var db = await ConnectAsync();
        var rows = await db.ExecuteAsync("DELETE FROM alongside_person WHERE used_at < now() - @days * interval '1 day'", new { days = Limits.DaysKept });
        var states = 0;

        try
        {
            // The app keeps nothing else for one person there, so every such row is notes from before the table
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
                CREATE TABLE IF NOT EXISTS alongside_person (
                    user_id text PRIMARY KEY, notes jsonb NOT NULL DEFAULT '[]', day integer NOT NULL DEFAULT 0, call_minutes integer NOT NULL DEFAULT 0,
                    answers integer NOT NULL DEFAULT 0, used_at timestamptz NOT NULL DEFAULT now(), forgotten integer NOT NULL DEFAULT 0);
                ALTER TABLE alongside_person ADD COLUMN IF NOT EXISTS forgotten integer NOT NULL DEFAULT 0;
                """);
            _hasTable = true;
        }

        return db;
    }
}
