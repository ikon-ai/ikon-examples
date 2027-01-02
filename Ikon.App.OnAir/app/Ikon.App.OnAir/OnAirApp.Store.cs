// What the app keeps, all of it in the database:
//   onair_studio     a person's studio: its id, which is the key to its page, and the document and running order of the programme they made last. Whose: that person's.
//                    Only people who have the studio's link read it. It goes when nobody has opened the studio for 90 days.
//   onair_used       how much a person has used today and yesterday of what costs money. Whose: that person's.
//                    One row a day is nobody's: the ready lines and the sample's lines that were made into sound, for the whole app.
//   onair_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old. The statement that saves a programme checks it,
//                    so a programme that was being made during a deletion leaves nothing behind. Whose: nobody's; it holds no id.
// The hosts' ready lines and the sample programme are kept as sound files (voices/). They hold nothing that a person wrote or said.
public partial class OnAirApp
{
    // When the database is slow, a page waits at most this long
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    private readonly Keeping _keeping = new();

    /// <summary>The programme a person made last, as the database has it.</summary>
    public sealed record Kept(Source Source, IReadOnlyList<Segment> Order, int Minutes, Tone Tone);

    private sealed record StudioRow(string UserId, string? Kept);

    private sealed record Studio(string UserId, Kept? Kept);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    // The first page of a new deployment waits for this before it asks for its studio
    private Task? _tables;
    private readonly Lock _tablesGate = new();

    private Task TablesAsync()
    {
        lock (_tablesGate)
        {
            return _tables ??= PrepareTablesAsync();
        }
    }

    private async Task<DateTime> DatabaseNowAsync()
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<DateTime>("SELECT clock_timestamp()");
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
                    CREATE TABLE IF NOT EXISTS onair_studio (id text PRIMARY KEY, user_id text NOT NULL UNIQUE, kept jsonb,
                        made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE TABLE IF NOT EXISTS onair_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS onair_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    """);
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

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it now, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        if (userId.Length == 0)
        {
            return DailyLimit.WhyNotCounted(what);
        }

        try
        {
            var used = await CountAsync(userId, what).WaitAsync(LongestCount);
            return DailyLimit.WhyNot(what, used);
        }
        catch (Exception e)
        {
            // When the count can't be saved, the paid service isn't used
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO onair_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = onair_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    /// <summary>The id of a person's studio. The first visit makes it, and a visit keeps it for another 90 days.</summary>
    private async Task<string> StudioOfAsync(string userId)
    {
        await TablesAsync();
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<string>("""
            INSERT INTO onair_studio (id, user_id) VALUES (@id, @userId)
            ON CONFLICT (user_id) DO UPDATE SET seen_at = now() RETURNING id
            """, new { id = NewId(), userId });
    }

    /// <summary>A studio by its id. Opening it keeps it for another 90 days.</summary>
    private async Task<Studio?> ReadStudioAsync(string id)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<StudioRow>("UPDATE onair_studio SET seen_at = now() WHERE id = @id RETURNING user_id AS UserId, kept::text AS Kept", new { id });

        if (row == null)
        {
            return null;
        }

        try
        {
            var kept = row.Kept == null ? null : JsonSerializer.Deserialize<Kept>(row.Kept, Stored.Json);
            return new Studio(row.UserId, kept is { Source.Passages.Count: > 0, Order.Count: > 0 } && RunningOrder.IsLength(kept.Minutes) ? kept : null);
        }
        catch (JsonException)
        {
            // A row from an older version of the app is no programme any more
            return new Studio(row.UserId, null);
        }
    }

    private async Task<bool> StudioExistsAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM onair_studio WHERE id = @id AND user_id = @userId)", new { id, userId });
    }

    /// <summary>Saves the programme that the studio is about to play, and tries again when that fails.</summary>
    /// <param name="since">When the programme began to be made, on this instance's clock. Nothing is written when its owner has deleted their data here since.</param>
    /// <param name="began">The same moment on the database's clock, which the statement that saves compares with the time of a deletion made by any instance.</param>
    /// <returns>Whether the programme may go on the air (not when its owner has deleted their data meanwhile), and whether it is in the database.</returns>
    private async Task<(bool MayGoOn, bool IsKept)> KeepProgrammeAsync(string userId, Kept kept, DateTimeOffset since, DateTime began)
    {
        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            try
            {
                var isKept = await _keeping.KeepAsync(userId, since, async () => await SaveProgrammeAsync(userId, kept, began) ? "kept" : null) != null;
                return (isKept, isKept);
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save the programme of studio {Tag} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), app.StoppingToken);
            }
        }

        // The programme plays anyway, and the page says that it will not be here the next time
        Log.Instance.Error($"The programme of studio {Tag} was not saved after {SaveAttempts} attempts");
        return (true, false);
    }

    /// <returns>Whether the studio is still its owner's and has the programme now.</returns>
    private async Task<bool> SaveProgrammeAsync(string userId, Kept kept, DateTime since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        var rows = await db.ExecuteAsync("""
            UPDATE onair_studio SET kept = @json::jsonb, seen_at = now() WHERE id = @id AND user_id = @userId
              AND NOT EXISTS (SELECT 1 FROM onair_forgotten f WHERE f.mark = @mark AND f.at >= @since)
            """, new { id = Room, userId, json = JsonSerializer.Serialize(kept, Stored.Json), mark, since }, saving);
        await saving.CommitAsync();
        return rows > 0;
    }

    /// <summary>"Delete my data". Only the counts of today and yesterday stay, or deleting would lift the limit.</summary>
    /// <remarks>The mark gets the database's own time, so that every instance compares with one clock. Nothing of the person's that began before is written after this, by any instance.</remarks>
    private async Task DeletePersonAsync(string userId)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO onair_forgotten (mark, at) VALUES (@mark, clock_timestamp()) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(onair_forgotten.at, EXCLUDED.at);
            DELETE FROM onair_studio WHERE user_id = @userId;
            """, new { userId, mark }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes the studios that nobody has opened for 90 days, the counts from before yesterday, and the marks of deletions that are older than a day. Nothing that began before such a deletion can still be running.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM onair_used WHERE day < current_date - 1;
            DELETE FROM onair_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM onair_studio WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
