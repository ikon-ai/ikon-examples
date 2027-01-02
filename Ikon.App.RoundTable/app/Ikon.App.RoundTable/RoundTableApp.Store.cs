// What the app keeps, all of it in the database and none of it in files that carry a person's id:
//   roundtable_memo       a memo: the decision as its owner put it, the proposal, where each adviser ended and the memo's sentences. Whose: that person's.
//                         Nobody else reads it unless its owner gave it a link (shared).
//   roundtable_used       how much a person has used today and yesterday of what costs money. Whose: that person's.
//   roundtable_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old. The statement that saves a memo checks it,
//                         so a debate that began before a deletion leaves nothing behind. Whose: nobody's; it holds no id.
public partial class RoundTableApp
{
    // When the database is slow, a page waits at most this long and then opens without what is saved
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    /// <summary>A person keeps this many memos. The oldest go when a new one is saved.</summary>
    private const int MostMemos = 40;

    private readonly Keeping _keeping = new();

    /// <summary>A memo in its owner's list.</summary>
    private sealed record MemoCard(string Id, string Proposal, string Headline, DateTime MadeAt, bool IsShared);

    private sealed record MemoRow(string Memo, bool IsShared, bool IsMine);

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
                    CREATE TABLE IF NOT EXISTS roundtable_memo (id text PRIMARY KEY, user_id text NOT NULL, memo jsonb NOT NULL, shared boolean NOT NULL DEFAULT false,
                        made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS roundtable_memo_user ON roundtable_memo (user_id, made_at DESC);
                    CREATE TABLE IF NOT EXISTS roundtable_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS roundtable_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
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
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO roundtable_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = roundtable_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    /// <summary>Saves the memo that the page already shows, and tries again when that fails.</summary>
    /// <param name="since">When the decision was put to the table.</param>
    private async Task KeepMemoAsync(int number, string userId, Memo memo, DateTimeOffset since)
    {
        var id = NewId();

        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            try
            {
                // Nothing that began before the person deleted their data is written after it, by this instance or by any other
                var saved = await _keeping.KeepAsync(userId, since, async () => await SaveMemoAsync(id, userId, memo, since) ? id : null);

                if (saved != null)
                {
                    ShowIf(number, v => v with { MemoId = id });
                    await LoadMemosAsync(userId);
                }

                return;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save memo {Short(id)} of user {userId} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), app.StoppingToken);
            }
        }

        Log.Instance.Error($"Memo {Short(id)} of user {userId} was not saved after {SaveAttempts} attempts");
        ShowIf(number, v => v with { IsMemoLost = true });
    }

    /// <returns>
    /// Whether the memo is in the database now. False when the person has deleted their data since the decision was put, so that nothing is kept.
    /// An attempt that follows one whose answer was lost finds the row already there, and that is a saved memo too.
    /// </returns>
    private async Task<bool> SaveMemoAsync(string id, string userId, Memo memo, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync("""
            INSERT INTO roundtable_memo (id, user_id, memo) SELECT @id, @userId, @json::jsonb
            WHERE NOT EXISTS (SELECT 1 FROM roundtable_forgotten f WHERE f.mark = @mark AND f.at >= @since)
            ON CONFLICT (id) DO NOTHING
            """, new { id, userId, json = JsonSerializer.Serialize(memo, Stored.Json), mark, since }, saving);
        await db.ExecuteAsync("""
            DELETE FROM roundtable_memo WHERE user_id = @userId AND id NOT IN (SELECT id FROM roundtable_memo WHERE user_id = @userId ORDER BY made_at DESC LIMIT @most)
            """, new { userId, most = MostMemos }, saving);
        var isKept = await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM roundtable_memo WHERE id = @id AND user_id = @userId)", new { id, userId }, saving);
        await saving.CommitAsync();
        return isKept;
    }

    /// <summary>A memo as its owner or, when it has a link, anybody may read it. Reading it keeps it for another 90 days.</summary>
    private async Task<(Memo Memo, bool IsShared, bool IsMine)?> ReadMemoAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<MemoRow>("""
            UPDATE roundtable_memo SET seen_at = now() WHERE id = @id AND (shared OR user_id = @userId)
            RETURNING memo::text AS Memo, shared AS IsShared, user_id = @userId AS IsMine
            """, new { id, userId });

        if (row == null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Memo>(row.Memo, Stored.Json) is { Stands.Count: Table.Seats } memo ? (memo, row.IsShared, row.IsMine) : null;
        }
        catch (JsonException)
        {
            // A row from an older version of the app is no memo any more
            return null;
        }
    }

    private async Task<IReadOnlyList<MemoCard>> ReadMemosAsync(string userId)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<MemoCard>("""
            SELECT id AS Id, COALESCE(memo->>'proposal', '') AS Proposal, COALESCE(memo->>'headline', '') AS Headline, made_at AS MadeAt, shared AS IsShared
            FROM roundtable_memo WHERE user_id = @userId ORDER BY made_at DESC LIMIT @most
            """, new { userId, most = MostMemos });
        return [.. rows];
    }

    /// <returns>False when the memo is not this person's, or is gone.</returns>
    private async Task<bool> SetSharedAsync(string id, string userId, bool isShared)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("UPDATE roundtable_memo SET shared = @isShared, seen_at = now() WHERE id = @id AND user_id = @userId", new { id, userId, isShared }) > 0;
    }

    private async Task<bool> DeleteMemoAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("DELETE FROM roundtable_memo WHERE id = @id AND user_id = @userId", new { id, userId }) > 0;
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
            INSERT INTO roundtable_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(roundtable_forgotten.at, EXCLUDED.at);
            DELETE FROM roundtable_memo WHERE user_id = @userId;
            """, new { userId, mark, at }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes the memos that nobody has opened for 90 days, the counts from before yesterday, and the marks of deletions that are older than a day. No debate that began before such a deletion can still be running.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM roundtable_used WHERE day < current_date - 1;
            DELETE FROM roundtable_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM roundtable_memo WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
