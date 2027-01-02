// What the app keeps:
//   blackout_escape     one row for each time a person got out: when, how much time was left, whether it was their own room, how many played, how many mistakes.
//                       Nothing about the room itself. Whose: that person's.
//   blackout_used       how much a person has used in a day of what costs money. A day's rows are deleted two nights later. Whose: that person's.
//   blackout_forgotten  when somebody last deleted their data, under a hash of their id, for a day. Every instance checks it in the statement that saves an escape,
//                       so nothing that began before a deletion is written after it, also by an instance that never heard of the deletion. Whose: nobody's; it holds no id.
// No photo, no picture from a scan and no list of a room's things is ever written here or anywhere else.
public partial class BlackoutApp
{
    // When the database is slow, a page waits at most this long and then goes on without what is saved
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    private readonly Keeping _keeping = new();

    /// <summary>One time somebody got out.</summary>
    private sealed record Escape(int SecondsLeft, bool IsOwn, int People, int Mistakes);

    /// <summary>What a person has to show for their escapes.</summary>
    private sealed record Record(int Escapes, int Best);

    private readonly ClientReactive<Record?> _record = new(null);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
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
                    CREATE TABLE IF NOT EXISTS blackout_escape (id bigserial PRIMARY KEY, user_id text NOT NULL, at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now(),
                        seconds_left integer NOT NULL, own_room boolean NOT NULL, people integer NOT NULL, mistakes integer NOT NULL);
                    CREATE INDEX IF NOT EXISTS blackout_escape_user ON blackout_escape (user_id);
                    CREATE TABLE IF NOT EXISTS blackout_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS blackout_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    """);
                return;
            }
            catch (Exception e) when (attempt < 6)
            {
                // Until the tables are there, every read and count fails, and each caller goes on without it
                Log.Instance.Warning($"Attempt {attempt} to prepare the tables in {Place} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 5), app.StoppingToken);
            }
        }
    }

    /// <summary>Counts one more of what costs money. The count and the check are one statement, so two pages of one person can't both get the last one.</summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        try
        {
            var used = await CountAsync(userId, what).WaitAsync(LongestCount);
            return DailyLimit.WhyNot(what, used);
        }
        catch (Exception e)
        {
            // When the count can't be saved, the paid service isn't used. The sample room and the ready lines go on
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO blackout_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = blackout_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    /// <summary>Writes an escape down for everybody who was in the game, and shows each of them their record.</summary>
    /// <param name="since">When the game began. Nothing is written for somebody who has deleted their data since.</param>
    private async Task KeepEscapeAsync(Table table, int number, IReadOnlyList<string> people, Escape escape, DateTimeOffset since)
    {
        var lost = 0;

        foreach (var userId in people)
        {
            if (!await KeepEscapeAsync(userId, escape, since))
            {
                lost++;
            }
        }

        if (lost > 0)
        {
            lock (table.Gate)
            {
                if (table.Number != number)
                {
                    return;
                }

                table.IsEscapeLost = true;
            }

            Show(table);
        }

        foreach (var client in app.Clients.Where(c => people.Contains(c.UserId)))
        {
            await LoadEscapesAsync(client.SessionId, client.UserId);
        }
    }

    /// <returns>False when it could not be saved after a few attempts.</returns>
    private async Task<bool> KeepEscapeAsync(string userId, Escape escape, DateTimeOffset since)
    {
        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            try
            {
                await _keeping.KeepAsync(userId, since, () => SaveEscapeAsync(userId, escape, since));
                return true;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save an escape of user {userId} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2));
            }
        }

        Log.Instance.Error($"An escape of user {userId} was not saved after {SaveAttempts} attempts");
        return false;
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    /// <returns>"saved", or null when the person has deleted their data since the game began, so that nothing is kept.</returns>
    private async Task<string?> SaveEscapeAsync(string userId, Escape escape, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        var rows = await db.ExecuteAsync("""
            INSERT INTO blackout_escape (user_id, seconds_left, own_room, people, mistakes)
            SELECT @userId, @SecondsLeft, @IsOwn, @People, @Mistakes
            WHERE NOT EXISTS (SELECT 1 FROM blackout_forgotten f WHERE f.mark = @mark AND f.at >= @since)
            """, new { userId, escape.SecondsLeft, escape.IsOwn, escape.People, escape.Mistakes, mark, since }, saving);
        await saving.CommitAsync();
        return rows > 0 ? "saved" : null;
    }

    /// <summary>Reads how often a person got out and their best time, and notes that they were here, which keeps their escapes for another 90 days.</summary>
    private async Task LoadEscapesAsync(int client, string userId)
    {
        try
        {
            var record = await ReadRecordAsync(userId).WaitAsync(LongestRead);

            if (app.Clients[client] != null)
            {
                _record.SetFor(client, record);
            }
        }
        catch (Exception e)
        {
            // The first screen then shows no record. The game is the same
            Log.Instance.Warning($"The escapes of user {userId} could not be read: {e.GetType().Name}");
        }
    }

    private async Task<Record?> ReadRecordAsync(string userId)
    {
        await using var db = await OpenAsync();
        var left = (await db.QueryAsync<int>("UPDATE blackout_escape SET seen_at = now() WHERE user_id = @userId RETURNING seconds_left", new { userId })).ToList();
        return left.Count == 0 ? null : new Record(left.Count, left.Max());
    }

    /// <summary>"Delete my data". Only the counts of what they used stay, or deleting would lift the day's limits.</summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is written after this, by any instance.</param>
    private async Task DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO blackout_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(blackout_forgotten.at, EXCLUDED.at);
            DELETE FROM blackout_escape WHERE user_id = @userId;
            """, new { userId, mark, at }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes the escapes of people who have not been here for 90 days, the counts from before yesterday, and the marks of deletions that no game can be older than.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM blackout_used WHERE day < current_date - 1;
            DELETE FROM blackout_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM blackout_escape WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
