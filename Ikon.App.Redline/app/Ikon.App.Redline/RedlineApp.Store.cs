// What the app keeps, all of it in the database and none of it in files that carry a person's id:
//   redline_compare    one comparison: the words of both versions paragraph by paragraph (the files are not kept), and what was written about the changes. Whose: the person who made it.
//                      Nobody else reads the versions. reader holds what somebody with the link gets, the changed words and the explanations, and link the address it is read by.
//                      Both are there only while the owner shares it, and each sharing has a new address.
//   redline_used       how much a person has used today and yesterday of what costs money. Whose: that person's.
//   redline_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old. The statements that save a comparison
//                      check it, so nothing that began before a deletion is written after it. Whose: nobody's; it holds no id.
public partial class RedlineApp
{
    // When the database is slow, a page waits at most this long and then says that it can't be read right now
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    /// <summary>A person keeps this many comparisons. One more is refused until one is deleted.</summary>
    private const int MostKept = 6;

    private readonly Keeping _keeping = new();
    private readonly Works _works = new();
    private readonly Turns _turns = new();

    /// <summary>A comparison in its owner's list.</summary>
    private sealed record Card(string Id, string OldName, string NewName, int Changes, DateTime MadeAt, bool IsShared);

    /// <param name="Id">The comparison's own id, for its owner. Empty for anybody else, who knows it only by its link.</param>
    /// <param name="Link">The address that the comparison is shared by, for its owner, or null.</param>
    private sealed record CompareRow(string Id, string OldName, string NewName, string Body, string Notes, bool IsShared, bool IsMine, string? Reader, string? Link);

    /// <summary>The two versions as a row keeps them.</summary>
    private sealed record Body(Source Old, Source New);

    private enum Saved
    {
        Kept,

        /// <summary>The person deleted their data after this began, so nothing is kept.</summary>
        Forgotten,

        /// <summary>The person has as many comparisons as they may keep.</summary>
        Refused,
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<DbConnection> OpenDbAsync()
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
                await using var db = await OpenDbAsync();
                await db.ExecuteAsync("""
                    CREATE TABLE IF NOT EXISTS redline_compare (id text PRIMARY KEY, user_id text NOT NULL, old_name text NOT NULL, new_name text NOT NULL, changes integer NOT NULL, body jsonb NOT NULL,
                        notes jsonb NOT NULL, shared boolean NOT NULL DEFAULT false, reader jsonb, made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS redline_compare_user ON redline_compare (user_id, made_at DESC);
                    CREATE TABLE IF NOT EXISTS redline_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS redline_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    ALTER TABLE redline_compare ADD COLUMN IF NOT EXISTS link text;
                    CREATE UNIQUE INDEX IF NOT EXISTS redline_compare_link ON redline_compare (link);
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
        await using var db = await OpenDbAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO redline_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = redline_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    private const string IsForgotten = "EXISTS (SELECT 1 FROM redline_forgotten f WHERE f.mark = @mark AND f.at >= @since)";

    /// <param name="since">When the first of the two versions began to arrive.</param>
    /// <returns>An attempt that follows one whose answer was lost finds the row already there, and that is a kept comparison too.</returns>
    private async Task<Saved> SaveAsync(string id, string userId, Source before, Source after, int changes, DateTimeOffset since)
    {
        await using var db = await OpenDbAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync($"""
            INSERT INTO redline_compare (id, user_id, old_name, new_name, changes, body, notes) SELECT @id, @userId, @oldName, @newName, @changes, @body::jsonb, @notes::jsonb
            WHERE NOT {IsForgotten} AND (SELECT count(*) FROM redline_compare WHERE user_id = @userId) < @most
            ON CONFLICT (id) DO NOTHING
            """, new
        {
            id, userId, oldName = before.Name, newName = after.Name, changes, body = JsonSerializer.Serialize(new Body(before, after), Stored.Json),
            notes = JsonSerializer.Serialize(new Explanations([], false), Stored.Json), mark, since, most = MostKept,
        }, saving);
        var isKept = await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM redline_compare WHERE id = @id AND user_id = @userId)", new { id, userId }, saving);
        var isForgotten = !isKept && await db.QueryFirstAsync<bool>($"SELECT {IsForgotten}", new { mark, since }, saving);
        await saving.CommitAsync();
        return isKept ? Saved.Kept : isForgotten ? Saved.Forgotten : Saved.Refused;
    }

    /// <summary>Writes what was said about the changes of a comparison that is still there and has no link. A comparison with a link stays as it was checked.</summary>
    /// <returns>False when the comparison is gone or has a link.</returns>
    /// <param name="since">When the explaining began. Nothing is written for a person who deleted their data after that.</param>
    private async Task<bool> SaveNotesAsync(string id, string userId, Explanations notes, DateTimeOffset since)
    {
        await using var db = await OpenDbAsync();
        return await db.ExecuteAsync($"UPDATE redline_compare SET notes = @notes::jsonb WHERE id = @id AND user_id = @userId AND NOT shared AND NOT {IsForgotten}",
            new { id, userId, notes = JsonSerializer.Serialize(notes, Stored.Json), mark = Stored.Mark(userId), since }) > 0;
    }

    private async Task<IReadOnlyList<Card>> ReadCardsAsync(string userId)
    {
        await using var db = await OpenDbAsync();
        return [.. await db.QueryAsync<Card>("""
            SELECT id AS Id, old_name AS OldName, new_name AS NewName, changes AS Changes, made_at AS MadeAt, shared AS IsShared FROM redline_compare WHERE user_id = @userId ORDER BY made_at DESC, id LIMIT @most
            """, new { userId, most = MostKept })];
    }

    /// <summary>A comparison as its owner reads it by its id, or as anybody reads it by the address of its link while it is shared: the owner gets the versions, anybody else only what was checked for the link.
    /// The id alone opens nothing for anybody but the owner. Reading it keeps it for another 90 days.</summary>
    private async Task<CompareRow?> ReadAsync(string id, string userId)
    {
        await using var db = await OpenDbAsync();
        return await db.QueryFirstOrDefaultAsync<CompareRow>("""
            UPDATE redline_compare SET seen_at = now() WHERE (id = @id AND user_id = @userId) OR (link = @id AND shared)
            RETURNING CASE WHEN user_id = @userId THEN id ELSE '' END AS Id, old_name AS OldName, new_name AS NewName, CASE WHEN user_id = @userId THEN body::text ELSE '' END AS Body,
                CASE WHEN user_id = @userId THEN notes::text ELSE '' END AS Notes, shared AS IsShared, user_id = @userId AS IsMine, CASE WHEN shared THEN reader::text END AS Reader,
                CASE WHEN user_id = @userId THEN link END AS Link
            """, new { id, userId });
    }

    /// <param name="reader">What somebody with the link gets, exactly as it was checked.</param>
    /// <param name="link">The new address of the link. An address that was stopped is never given again.</param>
    /// <returns>False when the comparison is not this person's or is gone.</returns>
    private async Task<bool> ShareRowAsync(string id, string userId, string reader, string link)
    {
        await using var db = await OpenDbAsync();
        return await db.ExecuteAsync("UPDATE redline_compare SET shared = true, reader = @reader::jsonb, link = @link, seen_at = now() WHERE id = @id AND user_id = @userId", new { id, userId, reader, link }) > 0;
    }

    /// <summary>Takes the link back, with what it showed.</summary>
    /// <returns>The address that the link had, or null when the comparison is not this person's, is gone or had no link.</returns>
    private async Task<string?> UnshareRowAsync(string id, string userId)
    {
        await using var db = await OpenDbAsync();
        return await db.QueryFirstOrDefaultAsync<string?>("""
            UPDATE redline_compare c SET shared = false, reader = NULL, link = NULL, seen_at = now() FROM (SELECT id, link FROM redline_compare WHERE id = @id AND user_id = @userId FOR UPDATE) was
            WHERE c.id = was.id RETURNING COALESCE(was.link, '')
            """, new { id, userId });
    }

    /// <returns>The address of the link that the comparison had, for the pages that have it open, or null.</returns>
    private async Task<string?> DeleteRowAsync(string id, string userId)
    {
        await using var db = await OpenDbAsync();
        return await db.QueryFirstOrDefaultAsync<string?>("DELETE FROM redline_compare WHERE id = @id AND user_id = @userId RETURNING CASE WHEN shared THEN link END", new { id, userId });
    }

    /// <summary>"Delete my data". Only the counts of today and yesterday stay, or deleting would lift the limit.</summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is kept after this, by any instance.</param>
    /// <returns>The addresses of the links that the person's comparisons had. The database knows them whichever instance deletes, so the pages that have one open can be told.</returns>
    private async Task<IReadOnlyList<string>> DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenDbAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("INSERT INTO redline_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(redline_forgotten.at, EXCLUDED.at)", new { mark, at }, deleting);
        List<string> links = [.. (await db.QueryAsync<string?>("DELETE FROM redline_compare WHERE user_id = @userId RETURNING CASE WHEN shared THEN link END", new { userId }, deleting)).Where(l => l != null).Select(l => l!)];
        await deleting.CommitAsync();
        return links;
    }

    /// <summary>Deletes the comparisons that nobody has opened for 90 days, the counts from before yesterday, and the marks of deletions that are older than a day.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenDbAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM redline_used WHERE day < current_date - 1;
            DELETE FROM redline_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM redline_compare WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }

    /// <summary>Saves something of a person's, three times at most, and nothing that began before they deleted their data.</summary>
    /// <returns>Null when it could not be saved after every attempt.</returns>
    private async Task<Saved?> KeepAsync(string userId, DateTimeOffset since, Func<Task<Saved>> save, string what)
    {
        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            try
            {
                var saved = await _keeping.KeepAsync(userId, since, async () => (object?)await save());
                return saved is Saved kept ? kept : Saved.Forgotten;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save {what} of user {userId} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), app.StoppingToken);
            }
        }

        Log.Instance.Error($"The {what} of user {userId} was not saved after {SaveAttempts} attempts");
        return null;
    }
}
