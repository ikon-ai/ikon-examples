// What the app keeps, all of it in the database:
//   telltale_plant      a person's plant: its id, which is the key to its page, which shift it is in and how far, the last handover note with the log it was written from
//                       (without anybody's id), and a recording if its owner uploaded one. Whose: that person's. It goes when nobody has opened it for 90 days.
//   telltale_event      what was pressed on a plant in its current shift (taken, looking, slowed, stopped), so the plant can be played again to where it stood.
//                       Whose: the plant's owner's, and it goes with the plant. The user_id says who pressed, and is cleared when that person deletes their data:
//                       the press stays, because the plant's readings depend on it. So this table is not declared as personal data, which would delete the row.
//   telltale_person     the name a person gave themselves, after it passed its check. Whose: that person's. It goes when they have not opened any plant for 90 days.
//   telltale_used       how much a person has used today and yesterday of what costs money. Whose: that person's. One row a day and kind is nobody's: the whole app's count.
//   telltale_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old. Whose: nobody's; it holds no id.
public partial class TelltaleApp
{
    // When the database is slow, a page waits at most this long
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);

    private readonly Keeping _keeping = new();

    // What was pressed and could not be saved yet. It is tried again with the next save
    private readonly ConcurrentQueue<(int Shift, Taken Taken, DateTime Since)> _unsaved = new();

    private int _savedTick;

    // The shift whose handover note is in the database. A note that is not there yet is saved with the next save of the plant
    private int _savedNoteShift;

    // How far the database's clock is ahead of this instance's, so that a moment here can be compared with a deletion's time there
    private TimeSpan _databaseAhead;

    private sealed record PlantRow(string UserId, int Shift, int Tick, string? Note, int? NoteShift, bool? NotePlain, bool? NoteRecorded, string? NoteLog, string? Recording);

    private sealed record EventRow(int Tick, int Seq, string Act, int Line, int Finding, string? UserId);

    /// <param name="Names">The names of the people who pressed something in the shift, by user id, as each passed its check.</param>
    private sealed record Plant(string UserId, int Shift, int Tick, NoteState? Note, Recording? Recording, IReadOnlyList<Taken> Taken, IReadOnlyDictionary<string, string> Names);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    // The first page of a new deployment waits for this before it asks for its plant
    private Task? _tables;
    private readonly Lock _tablesGate = new();

    private Task TablesAsync()
    {
        lock (_tablesGate)
        {
            // A start that failed is not kept: whoever asks next tries again, or the plant would stay closed for as long as the instance lives
            if (_tables is { IsCompleted: true, IsCompletedSuccessfully: false })
            {
                _tables = null;
            }

            return _tables ??= PrepareTablesAsync();
        }
    }

    /// <summary>Makes the tables, and tries again for a while when the database does not answer.</summary>
    private async Task PrepareTablesAsync()
    {
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            try
            {
                await using var db = await OpenAsync();
                await db.ExecuteAsync("""
                    CREATE TABLE IF NOT EXISTS telltale_plant (id text PRIMARY KEY, user_id text NOT NULL UNIQUE, shift integer NOT NULL DEFAULT 1, tick integer NOT NULL DEFAULT 0,
                        note text, note_shift integer, note_plain boolean, note_log jsonb, recording text,
                        made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE TABLE IF NOT EXISTS telltale_event (plant_id text NOT NULL REFERENCES telltale_plant (id) ON DELETE CASCADE, shift integer NOT NULL, tick integer NOT NULL,
                        act text NOT NULL, line integer NOT NULL, finding integer NOT NULL, user_id text, PRIMARY KEY (plant_id, shift, tick, act, line, finding));
                    CREATE INDEX IF NOT EXISTS telltale_event_user ON telltale_event (user_id) WHERE user_id IS NOT NULL;
                    CREATE TABLE IF NOT EXISTS telltale_person (user_id text PRIMARY KEY, name text NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE TABLE IF NOT EXISTS telltale_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS telltale_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    ALTER TABLE telltale_event ADD COLUMN IF NOT EXISTS seq integer NOT NULL DEFAULT 0;
                    ALTER TABLE telltale_plant ADD COLUMN IF NOT EXISTS note_recorded boolean;
                    """);
                _databaseAhead = await db.QueryFirstAsync<DateTime>("SELECT clock_timestamp()") - DateTime.UtcNow;
                return;
            }
            catch (Exception e) when (attempt < 6)
            {
                // Until the tables are there, every count fails, and so nothing that costs money runs
                Log.Instance.Warning($"Attempt {attempt} to prepare the tables failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 5), app.StoppingToken);
            }
        }
    }

    /// <summary>Counts one more of what costs money, for the person and for the whole app, and decides by what the database answers.</summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        if (userId.Length == 0)
        {
            return DailyLimit.WhyNotCounted(what);
        }

        try
        {
            var (mine, everyone) = await CountAsync(userId, what).WaitAsync(LongestCount);

            // No row came back where a count was at its limit: that count was not raised, and the request is refused
            return mine == null ? DailyLimit.WhyNot(what, isMineOver: true) : everyone == null ? DailyLimit.WhyNot(what, isMineOver: false) : null;
        }
        catch (Exception e)
        {
            // When the count can't be saved, the paid service isn't used
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    /// <summary>
    /// One statement that does what <see cref="DailyLimit.Take"/> says. The person's count goes up only while it is under their limit, and everybody's only when the person's did and
    /// only while it is under the ceiling. So a request that the person's own limit refuses is counted nowhere, and one person can't use up everybody's day.
    /// </summary>
    /// <returns>Each count after this request, or null where the request was refused by that count.</returns>
    private async Task<(int? Mine, int? Everyone)> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<(int?, int?)>("""
            WITH mine AS (
                INSERT INTO telltale_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = telltale_used.used + 1 WHERE telltale_used.used < @most RETURNING used),
            everyone AS (
                INSERT INTO telltale_used (user_id, day, what, used) SELECT @everyone, @day, @what, 1 FROM mine
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = telltale_used.used + 1 WHERE telltale_used.used < @ceiling RETURNING used)
            SELECT (SELECT used FROM mine), (SELECT used FROM everyone)
            """, new { userId, everyone = DailyLimit.Everyone, day = Today, what = what.ToString(), most = DailyLimit.Most(what), ceiling = DailyLimit.MostForAll(what) });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    /// <summary>The id of a person's plant. The first visit makes it, and a visit keeps it for another 90 days.</summary>
    private async Task<string> PlantOfAsync(string userId)
    {
        await TablesAsync();
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<string>("""
            INSERT INTO telltale_plant (id, user_id) VALUES (@id, @userId)
            ON CONFLICT (user_id) DO UPDATE SET seen_at = now() RETURNING id
            """, new { id = NewId(), userId });
    }

    /// <summary>A plant by its id, with what was pressed in its current shift. Opening it keeps it for another 90 days.</summary>
    private async Task<Plant?> ReadPlantAsync(string id)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<PlantRow>("""
            UPDATE telltale_plant SET seen_at = now() WHERE id = @id
            RETURNING user_id AS UserId, shift AS Shift, tick AS Tick, note AS Note, note_shift AS NoteShift, note_plain AS NotePlain, note_recorded AS NoteRecorded, note_log::text AS NoteLog, recording AS Recording
            """, new { id });

        if (row == null)
        {
            return null;
        }

        // Within a tick in the order things were pressed, or two presses of the same quarter of a second could be played again the other way round
        var events = await db.QueryAsync<EventRow>("SELECT tick AS Tick, seq AS Seq, act AS Act, line AS Line, finding AS Finding, user_id AS UserId FROM telltale_event WHERE plant_id = @id AND shift = @shift ORDER BY tick, seq",
            new { id, shift = row.Shift });
        List<Taken> taken = [.. events.Where(e => Enum.TryParse<Act>(e.Act, out _)).Select(e => new Taken(e.Tick, Enum.Parse<Act>(e.Act), e.Line, e.Finding, e.UserId ?? "", e.Seq))];

        // Whoever pressed something is named in the log by the name they have now, also when they are not here
        string[] pressed = [.. taken.Select(t => t.By).Where(by => by.Length > 0).Distinct()];
        var names = pressed.Length == 0 ? [] : (await db.QueryAsync<(string UserId, string Name)>("SELECT user_id, name FROM telltale_person WHERE user_id = ANY(@pressed)", new { pressed })).ToDictionary(n => n.UserId, n => n.Name);
        NoteState? note = null;

        if (row is { Note: { } text, NoteShift: { } noteShift })
        {
            IReadOnlyList<Entry> entries = [];

            try
            {
                entries = row.NoteLog == null ? [] : JsonSerializer.Deserialize<List<Entry>>(row.NoteLog, Stored.Json) ?? [];
            }
            catch (JsonException)
            {
                // A log from an older version of the app is not shown. The note itself is text and still is
            }

            note = new NoteState(noteShift, text, IsWriting: false, row.NotePlain ?? true, row.NoteRecorded ?? false, entries);
        }

        // A recording that an older version took and this one can't read is left out: the plant runs its simulation
        var recording = row.Recording == null ? null : Csv.Read(row.Recording, out _);
        return new Plant(row.UserId, row.Shift, row.Tick, note, recording, taken, names);
    }

    private async Task<bool> PlantExistsAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM telltale_plant WHERE id = @id AND user_id = @userId)", new { id, userId });
    }

    /// <summary>
    /// Saves how far the plant has got, and what was pressed and not saved yet. It only ever moves a plant forward, and it writes to a row that must still be there,
    /// so a plant that its owner deleted is not brought back.
    /// </summary>
    /// <remarks>After a shift has ended, the save also writes its handover note and the log it was written from, and deletes what was pressed in earlier shifts, until that has worked once.</remarks>
    private async Task SaveProgressAsync()
    {
        string owner;
        int shift, tick;
        NoteState? note;

        lock (_gate)
        {
            note = _note != null && _note.Shift != _savedNoteShift ? _note : null;

            if (_watch == null || _owner.Length == 0 || note == null && _watch.Tick == _savedTick)
            {
                return;
            }

            (owner, shift, tick) = (_owner, _shift, _watch.Tick);
        }

        try
        {
            await using var db = await OpenAsync();
            int rows;

            if (note != null)
            {
                // The log is kept without who did what: a person's id is in telltale_event only, where a deletion finds it
                var log = JsonSerializer.Serialize(note.Entries.Select(e => e with { By = "" }), Stored.Json);
                rows = await db.ExecuteAsync("""
                    UPDATE telltale_plant SET shift = @shift, tick = @tick, note = @text, note_shift = @noteShift, note_plain = @isPlain, note_recorded = @isRecorded, note_log = @log::jsonb, seen_at = now()
                    WHERE id = @id AND user_id = @owner AND (shift < @shift OR shift = @shift AND tick <= @tick);
                    DELETE FROM telltale_event WHERE plant_id = @id AND shift < @shift;
                    """, new { id = Room, owner, shift, tick, text = note.Text, noteShift = note.Shift, isPlain = note.IsPlain, isRecorded = note.IsRecorded, log });
            }
            else
            {
                rows = await db.ExecuteAsync("UPDATE telltale_plant SET shift = @shift, tick = @tick, seen_at = now() WHERE id = @id AND user_id = @owner AND (shift < @shift OR shift = @shift AND tick <= @tick)",
                    new { id = Room, owner, shift, tick });
            }

            lock (_gate)
            {
                _savedTick = shift == _shift ? tick : _savedTick;

                // A note counts as saved only when what was written is still its text. One that the shift lead has written meanwhile is written with the next save
                if (note != null && rows > 0 && (_note == null || _note.Shift != note.Shift || _note.Text == note.Text))
                {
                    _savedNoteShift = note.Shift;
                }
            }

            if (rows == 0)
            {
                // Nothing was written: the plant may have been deleted by an instance whose word did not reach this one
                await CheckStillHereAsync();
            }
        }
        catch (Exception e)
        {
            // It is tried again a quarter of a minute later, and when the last page leaves
            Log.Instance.Warning($"Plant {Tag} could not save where it stands: {e.GetType().Name}");
        }

        await SaveUnsavedAsync();
    }

    /// <summary>Saves the note that the shift lead wrote, over the one that code wrote. The row gets its shift's note with the plant's save, which may still be under way, so no row yet is tried again.</summary>
    private async Task SaveNoteAsync(int shift, string text)
    {
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            try
            {
                await using var db = await OpenAsync();
                var rows = await db.ExecuteAsync("UPDATE telltale_plant SET note = @text, note_plain = false WHERE id = @id AND user_id = @owner AND note_shift = @shift", new { id = Room, owner = _owner, shift, text });

                if (rows > 0)
                {
                    return;
                }

                // Not there yet, or the plant has been deleted. The plant's own save writes the note it has when it comes, which by then is this one
                Log.Instance.Debug($"The handover note of plant {Tag} has no row yet, attempt {attempt}");
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save the handover note of plant {Tag} failed: {e.GetType().Name}");
            }

            await Task.Delay(TimeSpan.FromSeconds(attempt * 2), app.StoppingToken);
        }

        lock (_gate)
        {
            // The plant's next save writes it: the note is not marked as saved until its text is in the database
            if (_note is { } current && current.Shift == shift && _savedNoteShift == shift)
            {
                _savedNoteShift = 0;
            }
        }

        Log.Instance.Warning($"The handover note of plant {Tag} was not saved in 4 attempts, and is left to the plant's next save");
    }

    /// <summary>Saves what somebody pressed. When that fails, it waits in a queue and is tried again with every save of the plant.</summary>
    private async Task SaveTakenAsync(int shift, Taken taken)
    {
        var since = DateTime.UtcNow + _databaseAhead - TimeSpan.FromSeconds(2);

        try
        {
            await WriteTakenAsync(shift, taken, since);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A press in plant {Tag} is not saved yet: {e.GetType().Name}");
            _unsaved.Enqueue((shift, taken, since));
        }
    }

    private async Task SaveUnsavedAsync()
    {
        for (var i = _unsaved.Count; i > 0 && _unsaved.TryDequeue(out var waiting); i--)
        {
            try
            {
                await WriteTakenAsync(waiting.Shift, waiting.Taken, waiting.Since);
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"A press in plant {Tag} is still not saved: {e.GetType().Name}");
                _unsaved.Enqueue(waiting);
                return;
            }
        }
    }

    /// <summary>
    /// Writes one press. The press itself is the plant's, and is written as long as the plant is there. Who pressed is the person's: it is left out when they have deleted
    /// their data since, which the statement reads in the same transaction that a deletion locks.
    /// </summary>
    /// <param name="since">When it was pressed, on the database's clock, a little early to be on the safe side.</param>
    private async Task WriteTakenAsync(int shift, Taken taken, DateTime since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(taken.By);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync("""
            INSERT INTO telltale_event (plant_id, shift, tick, seq, act, line, finding, user_id)
            SELECT @id, @shift, @tick, @seq, @act, @line, @finding,
                CASE WHEN @userId = '' OR EXISTS (SELECT 1 FROM telltale_forgotten f WHERE f.mark = @mark AND f.at >= @since) THEN NULL ELSE @userId END
            WHERE EXISTS (SELECT 1 FROM telltale_plant p WHERE p.id = @id)
            ON CONFLICT DO NOTHING
            """, new { id = Room, shift, tick = taken.Tick, seq = taken.Order, act = taken.Act.ToString(), line = taken.Line, finding = taken.Finding, userId = taken.By, mark, since }, saving);
        await saving.CommitAsync();
    }

    /// <summary>A person's name, as it passed its check when it was saved. Reading it keeps it for another 90 days.</summary>
    /// <returns>Whether it could be read, and the name, which is null when they have none. Somebody whose name can't be read is an operator with a number.</returns>
    private async Task<(bool IsRead, string? Name)> NameOfAsync(string userId)
    {
        try
        {
            await using var db = await OpenAsync();
            return (true, await db.QueryFirstOrDefaultAsync<string?>("UPDATE telltale_person SET seen_at = now() WHERE user_id = @userId RETURNING name", new { userId }).WaitAsync(LongestRead));
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The name of user {userId} could not be read: {e.GetType().Name}");
            return (false, null);
        }
    }

    /// <returns>Whether the name is saved: not when the person has deleted their data since they asked for it.</returns>
    private async Task<bool> WriteNameAsync(string userId, string name, DateTime since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        var rows = await db.ExecuteAsync("""
            INSERT INTO telltale_person (user_id, name) SELECT @userId, @name
            WHERE NOT EXISTS (SELECT 1 FROM telltale_forgotten f WHERE f.mark = @mark AND f.at >= @since)
            ON CONFLICT (user_id) DO UPDATE SET name = EXCLUDED.name, seen_at = now()
            """, new { userId, name, mark, since }, saving);
        await saving.CommitAsync();
        return rows > 0;
    }

    private async Task DeleteNameAsync(string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM telltale_person WHERE user_id = @userId", new { userId });
    }

    /// <summary>Saves a recording for the plant, or takes it away, and begins a shift on it.</summary>
    /// <param name="stop">Ends the statement itself. A statement that only its caller stopped waiting for would still be written, and the plant would then be a shift behind its own row.</param>
    private async Task<bool> WriteRecordingAsync(string owner, string? text, int shift, CancellationToken stop)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync(stop);
        var rows = await db.ExecuteAsync(new CommandDefinition("UPDATE telltale_plant SET recording = @text, shift = @shift, tick = 0, seen_at = now() WHERE id = @id AND user_id = @owner AND shift < @shift",
            new { id = Room, owner, text, shift }, saving, cancellationToken: stop));

        if (rows > 0)
        {
            // What was pressed in the shift that this one replaces is of no use to anybody now
            await db.ExecuteAsync(new CommandDefinition("DELETE FROM telltale_event WHERE plant_id = @id AND shift < @shift", new { id = Room, shift }, saving, cancellationToken: stop));
        }

        await saving.CommitAsync(stop);
        return rows > 0;
    }

    /// <summary>"Delete my data". Only the counts of today and yesterday stay, or deleting would lift the limit.</summary>
    /// <remarks>The mark gets the database's own time, so that every instance compares with one clock. What the person pressed on other people's plants stays, without their id.</remarks>
    private async Task DeletePersonAsync(string userId)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO telltale_forgotten (mark, at) VALUES (@mark, clock_timestamp()) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(telltale_forgotten.at, EXCLUDED.at);
            DELETE FROM telltale_plant WHERE user_id = @userId;
            UPDATE telltale_event SET user_id = NULL WHERE user_id = @userId;
            DELETE FROM telltale_person WHERE user_id = @userId;
            """, new { userId, mark }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes the plants that nobody has opened for 90 days, the names of people who opened none for as long, the counts from before yesterday, and the marks of deletions that are older than a day.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM telltale_used WHERE day < current_date - 1;
            DELETE FROM telltale_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM telltale_plant WHERE seen_at < now() - interval '90 days';
            DELETE FROM telltale_person WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
