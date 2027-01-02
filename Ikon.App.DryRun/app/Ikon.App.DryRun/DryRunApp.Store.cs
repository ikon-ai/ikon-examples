// What the app keeps, all of it in the database and none of it in files that carry a person's id:
//   dryrun_rehearsal  a rehearsal that ended, or that was left for a moment to be tried again: its scene, what the person wrote about themselves, the timed transcript of what both sides said, the other side's mind before each of the
//                     person's lines, the counted facts and the comments. Whose: that person's. Nobody else reads it unless its owner gave it a link (shared), and then only
//                     the debrief: never the minds. The person's voice is in no row and in no file.
//                     A row is written once and never changed, so a link always shows the text that was checked for it.
//   dryrun_used       how much a person has used today and yesterday of what costs money. Whose: that person's.
//                     One row a day is nobody's: the app's own lines that were made into sound, for the whole app.
//   dryrun_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old. The statement that saves a rehearsal checks it,
//                     so a rehearsal that began before a deletion leaves nothing behind. Whose: nobody's; it holds no id.
public partial class DryRunApp
{
    // When the database is slow, a page waits at most this long and then opens without what is saved
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LongestPreparing = TimeSpan.FromSeconds(8);
    private const int SaveAttempts = 3;

    /// <summary>A person keeps this many rehearsals. When a new one is saved, the oldest go, those without a link first.</summary>
    private const int MostKept = 30;

    private readonly Keeping _keeping = new();
    private Task _tables = Task.CompletedTask;

    /// <summary>A rehearsal as the database has it.</summary>
    /// <param name="Turns">How often the other side has spoken in it, moments tried again included.</param>
    /// <param name="From">The rehearsal it began from, when it began at a moment of an earlier one. That one may have been deleted since.</param>
    public sealed record Kept(string Scene, string Intro, Take Take, Facts Facts, IReadOnlyList<Comment> Comments, int Turns, int Proposed, int Refused, int Noted, int NotesRefused, int ReplyMs, string? From = null);

    /// <summary>A rehearsal in its owner's list.</summary>
    /// <param name="IsBranch">It began at a moment of an earlier rehearsal.</param>
    private sealed record Card(string Id, string Scene, string Outcome, string Terms, DateTime MadeAt, bool IsShared, bool IsBranch);

    private sealed record Row(string Body, bool IsShared, bool IsMine);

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
                    CREATE TABLE IF NOT EXISTS dryrun_rehearsal (id text PRIMARY KEY, user_id text NOT NULL, body jsonb NOT NULL, shared boolean NOT NULL DEFAULT false,
                        made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS dryrun_rehearsal_user ON dryrun_rehearsal (user_id, made_at DESC);
                    CREATE TABLE IF NOT EXISTS dryrun_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS dryrun_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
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

    /// <summary>Counts one more of what costs money: the model, the voices, the recognizer and the safety check each have a count, and the count and its check are one statement.</summary>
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
            // When the count can't be saved, the paid service isn't used
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        // The first page of the first instance may come before the tables are there
        await _tables;
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO dryrun_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = dryrun_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    /// <summary>Saves the rehearsal that the page already shows, and tries again when that fails.</summary>
    /// <param name="id">Its id, which is new: a rehearsal that began at a moment of an earlier one is saved beside it, never over it.</param>
    /// <param name="since">When the rehearsal began in this room.</param>
    private async Task KeepAsync(int number, string id, string userId, Kept kept, DateTimeOffset since)
    {
        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            try
            {
                // Nothing that began before the person deleted their data is written after it, by this instance or by any other
                var saved = await _keeping.KeepAsync(userId, since, async () => await SaveAsync(id, userId, kept, since) ? id : null);

                if (saved != null)
                {
                    ShowIf(number, v => v.Debrief == null ? v : v with { Debrief = v.Debrief with { Id = id } });
                    await LoadListAsync(userId);
                }

                return;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save rehearsal {Short(id)} of user {userId} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), app.StoppingToken);
            }
        }

        Log.Instance.Error($"Rehearsal {Short(id)} of user {userId} was not saved after {SaveAttempts} attempts");
        ShowIf(number, v => v.Debrief == null ? v : v with { Debrief = v.Debrief with { IsLost = true } });
    }

    /// <returns>
    /// Whether the rehearsal is in the database now. False when the person has deleted their data since it began, so that nothing is kept.
    /// A row is never written over: a second attempt at a save that did get through changes nothing.
    /// </returns>
    private async Task<bool> SaveAsync(string id, string userId, Kept kept, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync("""
            INSERT INTO dryrun_rehearsal (id, user_id, body) SELECT @id, @userId, @json::jsonb
            WHERE NOT EXISTS (SELECT 1 FROM dryrun_forgotten f WHERE f.mark = @mark AND f.at >= @since)
            ON CONFLICT (id) DO NOTHING
            """, new { id, userId, json = JsonSerializer.Serialize(kept, Stored.Json), mark, since }, saving);
        await db.ExecuteAsync("""
            DELETE FROM dryrun_rehearsal WHERE user_id = @userId AND id <> @id
                AND id NOT IN (SELECT id FROM dryrun_rehearsal WHERE user_id = @userId ORDER BY (id = @id) DESC, shared DESC, made_at DESC LIMIT @most)
            """, new { id, userId, most = MostKept }, saving);
        var isKept = await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM dryrun_rehearsal WHERE id = @id AND user_id = @userId)", new { id, userId }, saving);
        await saving.CommitAsync();
        return isKept;
    }

    /// <summary>A rehearsal as its owner or, when it has a link, anybody may read it. Reading it keeps it for another 90 days.</summary>
    private async Task<(Kept Kept, bool IsShared, bool IsMine)?> ReadAsync(string id, string userId)
    {
        // The first page of the first instance may come before the tables are there
        await _tables.WaitAsync(LongestPreparing);
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<Row>("""
            UPDATE dryrun_rehearsal SET seen_at = now() WHERE id = @id AND (shared OR user_id = @userId)
            RETURNING body::text AS Body, shared AS IsShared, user_id = @userId AS IsMine
            """, new { id, userId });

        if (row == null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Kept>(row.Body, Stored.Json) is { Take: not null, Facts: not null, Comments: not null } kept && Scenes.Of(kept.Scene) is { } scene && kept.Take.IsSound(scene)
                ? (kept, row.IsShared, row.IsMine)
                : null;
        }
        catch (JsonException)
        {
            // A row from an older version of the app can no longer be read as a rehearsal
            return null;
        }
    }

    /// <summary>
    /// The app's own lines can't be kept as files, so making them would be paid for by every visitor again. The day's count of them is set to its limit,
    /// and until tomorrow every instance shows them as text.
    /// </summary>
    private async Task SpendClipsAsync()
    {
        try
        {
            await using var db = await OpenAsync();
            await db.ExecuteAsync("""
                INSERT INTO dryrun_used (user_id, day, what, used) VALUES (@who, @day, @what, @most)
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = GREATEST(dryrun_used.used, @most)
                """, new { who = ReadyLines, day = Today, what = Costly.Clip.ToString(), most = DailyLimit.Most(Costly.Clip) + 1 });
        }
        catch (Exception e)
        {
            // This instance makes no more of them anyway (_isSilent). Another may make some, up to the day's count
            Log.Instance.Warning($"The day's count of the app's own lines could not be closed: {e.GetType().Name}");
        }
    }

    /// <summary>Whether somebody deleted their data at or after a moment. An instance that missed the word of it asks here.</summary>
    private async Task<bool> IsForgottenAsync(string userId, DateTimeOffset since)
    {
        await _tables.WaitAsync(LongestPreparing);
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM dryrun_forgotten WHERE mark = @mark AND at >= @since)", new { mark = Stored.Mark(userId), since });
    }

    private async Task<IReadOnlyList<Card>> ReadListAsync(string userId)
    {
        await _tables.WaitAsync(LongestPreparing);
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<Card>("""
            SELECT id AS Id, COALESCE(body->>'scene', '') AS Scene, COALESCE(body->'facts'->>'outcome', '') AS Outcome, COALESCE(body->'facts'->>'terms', '') AS Terms, made_at AS MadeAt, shared AS IsShared,
                COALESCE(body->>'from', '') <> '' AS IsBranch
            FROM dryrun_rehearsal WHERE user_id = @userId ORDER BY made_at DESC LIMIT @most
            """, new { userId, most = MostKept });
        return [.. rows];
    }

    /// <returns>False when the rehearsal is not this person's, or is gone.</returns>
    private async Task<bool> SetSharedAsync(string id, string userId, bool isShared)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("UPDATE dryrun_rehearsal SET shared = @isShared, seen_at = now() WHERE id = @id AND user_id = @userId", new { id, userId, isShared }) > 0;
    }

    private async Task<bool> DeleteRowAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("DELETE FROM dryrun_rehearsal WHERE id = @id AND user_id = @userId", new { id, userId }) > 0;
    }

    /// <summary>"Delete my data". Only the counts of today and yesterday stay, or deleting would lift the limit.</summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is written after this, by any instance.</param>
    private async Task DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO dryrun_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(dryrun_forgotten.at, EXCLUDED.at);
            DELETE FROM dryrun_rehearsal WHERE user_id = @userId;
            """, new { userId, mark, at }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes the rehearsals that nobody has opened for 90 days, the counts from before yesterday, and the marks of deletions that are older than a day. No rehearsal that began before such a deletion can still be running.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM dryrun_used WHERE day < current_date - 1;
            DELETE FROM dryrun_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM dryrun_rehearsal WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
