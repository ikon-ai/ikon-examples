// What the app keeps, all of it in the database and none of it in files that carry a person's id:
//   shortlist_offer      the words of an offer that a person added, paragraph by paragraph. The file itself is not kept. Whose: that person's. Nobody else ever reads it.
//   shortlist_board      a person's one comparison: what they need, how prices are counted, and what a model claimed about each of their offers (Rules/Board.cs), with the number of the change it was
//                        saved for: a save is written only over a lower number. Whose: that person's. Nobody else reads it.
//   shortlist_link       the table as its owner shared it: requirements, scores and quoted words, already checked (Table.ForReader). It holds no more of an offer than the quoted words. Whose: its owner's.
//                        Anybody with the id reads it. One for each person.
//   shortlist_used       how much a person has used today and yesterday of what costs money. Whose: that person's.
//   shortlist_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old. The statements that save an offer, a board
//                        or a link check it, so nothing that began before a deletion is written after it. Whose: nobody's; it holds no id.
public partial class ShortlistApp
{
    // When the database is slow, a page waits at most this long and then says that it can't be read right now
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    /// <summary>A person compares this many offers. One more is refused until one is deleted.</summary>
    private const int MostOffers = 6;

    private readonly Keeping _keeping = new();

    private sealed record OfferRow(string Id, string Name, int Pages, string Body);

    private sealed record LinkRow(string Body, bool IsMine);

    /// <param name="IsNamed">Whether the link shows the offers' names. They are left out when they did not pass their check.</param>
    private sealed record LinkCard(string Id, DateTime MadeAt, bool IsNamed);

    private sealed record BoardRow(string Body, long Version);

    private enum Saved
    {
        Kept,

        /// <summary>The person deleted their data after this began, so nothing is kept.</summary>
        Forgotten,

        /// <summary>The person has as many offers as they may keep.</summary>
        Refused,
    }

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
                    CREATE TABLE IF NOT EXISTS shortlist_offer (id text PRIMARY KEY, user_id text NOT NULL, name text NOT NULL, pages integer NOT NULL, chars integer NOT NULL, body jsonb NOT NULL,
                        made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS shortlist_offer_user ON shortlist_offer (user_id, made_at);
                    CREATE TABLE IF NOT EXISTS shortlist_board (user_id text PRIMARY KEY, body jsonb NOT NULL, made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE TABLE IF NOT EXISTS shortlist_link (id text PRIMARY KEY, user_id text NOT NULL UNIQUE, body jsonb NOT NULL, made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE TABLE IF NOT EXISTS shortlist_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS shortlist_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    ALTER TABLE shortlist_board ADD COLUMN IF NOT EXISTS version bigint NOT NULL DEFAULT 0;
                    ALTER TABLE shortlist_link ADD COLUMN IF NOT EXISTS named boolean NOT NULL DEFAULT true;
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

    // The count and the check are one statement: two pages that ask in the same moment get two different numbers
    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO shortlist_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = shortlist_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    private const string IsForgotten = "EXISTS (SELECT 1 FROM shortlist_forgotten f WHERE f.mark = @mark AND f.at >= @since)";

    /// <param name="since">When the file began to arrive, or the text was pasted.</param>
    /// <returns>An attempt that follows one whose answer was lost finds the row already there, and that is a kept offer too.</returns>
    private async Task<Saved> SaveOfferAsync(string userId, Doc doc, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync($"""
            INSERT INTO shortlist_offer (id, user_id, name, pages, chars, body) SELECT @id, @userId, @name, @pages, @chars, @body::jsonb
            WHERE NOT {IsForgotten} AND (SELECT count(*) FROM shortlist_offer WHERE user_id = @userId) < @most
            ON CONFLICT (id) DO NOTHING
            """, new { id = doc.Id, userId, name = doc.Name, pages = doc.Pages, chars = doc.Chars, body = JsonSerializer.Serialize(doc.Blocks, Stored.Json), mark, since, most = MostOffers }, saving);
        var isKept = await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM shortlist_offer WHERE id = @id AND user_id = @userId)", new { id = doc.Id, userId }, saving);
        var isForgotten = !isKept && await db.QueryFirstAsync<bool>($"SELECT {IsForgotten}", new { mark, since }, saving);
        await saving.CommitAsync();
        return isKept ? Saved.Kept : isForgotten ? Saved.Forgotten : Saved.Refused;
    }

    /// <summary>A person's offers with their words, for that person alone. Reading them keeps them, and the comparison, for another 90 days.</summary>
    private async Task<(IReadOnlyList<Doc> Offers, Board? Board, long Version, LinkCard? Link)> ReadMineAsync(string userId)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<OfferRow>("""
            WITH seen AS (UPDATE shortlist_offer SET seen_at = now() WHERE user_id = @userId RETURNING id, name, pages, body::text AS body, made_at)
            SELECT id AS Id, name AS Name, pages AS Pages, body AS Body FROM seen ORDER BY made_at, id LIMIT @most
            """, new { userId, most = MostOffers });
        var board = await db.QueryFirstOrDefaultAsync<BoardRow>("UPDATE shortlist_board SET seen_at = now() WHERE user_id = @userId RETURNING body::text AS Body, version AS Version", new { userId });
        var link = await db.QueryFirstOrDefaultAsync<LinkCard>("SELECT id AS Id, made_at AS MadeAt, named AS IsNamed FROM shortlist_link WHERE user_id = @userId", new { userId });
        return ([.. rows.Select(r => new Doc(r.Id, r.Name, r.Pages, JsonSerializer.Deserialize<List<Block>>(r.Body, Stored.Json) ?? []))], board == null ? null : ReadBoard(board.Body), board?.Version ?? 0, link);
    }

    private static Board? ReadBoard(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Board>(json, Stored.Json) is { Requirements: not null, Terms: not null, Findings: not null, Picks: not null } board
                ? board with { Requirements = Requirements.Tidy(board.Requirements), Terms = board.Terms.Tidy() }
                : null;
        }
        catch (JsonException)
        {
            // A row from an older version of the app may not be readable as a board. The offers are still there, and the person compares again
            return null;
        }
    }

    /// <summary>Saves the person's comparison under the number of the change it was made for. The statement itself refuses a number that is not higher than the one kept, so a save that comes late,
    /// from a retry or from another instance, never puts an older comparison over a newer one.</summary>
    /// <param name="since">When the comparison in memory began: its reading from the database, or the deletion after which it started empty.</param>
    /// <returns>False when the person has deleted their data since, so nothing is kept.</returns>
    private async Task<bool> SaveBoardAsync(string userId, Board board, long version, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        await db.ExecuteAsync(LockPerson, new { mark = Stored.Mark(userId) }, saving);
        var isKept = await WriteBoardAsync(db, saving, userId, board, version, since);
        await saving.CommitAsync();
        return isKept;
    }

    private static async Task<bool> WriteBoardAsync(DbConnection db, DbTransaction saving, string userId, Board board, long version, DateTimeOffset since)
    {
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync($"""
            INSERT INTO shortlist_board (user_id, body, version) SELECT @userId, @body::jsonb, @version WHERE NOT {IsForgotten}
            ON CONFLICT (user_id) DO UPDATE SET body = EXCLUDED.body, version = EXCLUDED.version, seen_at = now() WHERE shortlist_board.version < EXCLUDED.version
            """, new { userId, body = JsonSerializer.Serialize(board, Stored.Json), version, mark, since }, saving);
        return !await db.QueryFirstAsync<bool>($"SELECT {IsForgotten}", new { mark, since }, saving);
    }

    /// <summary>Deletes an offer, the link with it (the shared table may quote the offer), and what was found in the offer, which holds the model's copies of its words: all in one transaction,
    /// so none of the three stays behind when the page closes. It takes the person's lock, as sharing does, so a link that quotes the offer is not made while it is being deleted.</summary>
    /// <param name="board">The comparison without the offer, and the number it is saved under.</param>
    /// <returns>The id of the link that was deleted, or null.</returns>
    private async Task<string?> DeleteOfferRowsAsync(string id, string userId, Board board, long version, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        await db.ExecuteAsync(LockPerson, new { mark = Stored.Mark(userId) }, deleting);
        var link = await db.QueryFirstOrDefaultAsync<string>("DELETE FROM shortlist_link WHERE user_id = @userId RETURNING id", new { userId }, deleting);
        await db.ExecuteAsync("DELETE FROM shortlist_offer WHERE id = @id AND user_id = @userId", new { id, userId }, deleting);
        await WriteBoardAsync(db, deleting, userId, board, version, since);
        await deleting.CommitAsync();
        return link;
    }

    /// <summary>Gives the person's table a link, or replaces what their link shows. The id stays the same: the row keeps the one it was first given, and that is the one returned.</summary>
    /// <param name="offers">The offers that the table quotes. The link is made only while all of them are still there.</param>
    /// <returns>The link, or null when the person deleted their data or one of the offers meanwhile.</returns>
    private async Task<LinkCard?> SaveLinkAsync(string userId, string id, string body, bool isNamed, string[] offers, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        var link = await db.QueryFirstOrDefaultAsync<LinkCard>($"""
            INSERT INTO shortlist_link (id, user_id, body, named) SELECT @id, @userId, @body::jsonb, @isNamed
            WHERE NOT {IsForgotten} AND (SELECT count(*) FROM shortlist_offer WHERE user_id = @userId AND id = ANY(@offers)) = @count
            ON CONFLICT (user_id) DO UPDATE SET body = EXCLUDED.body, named = EXCLUDED.named, made_at = now(), seen_at = now()
            RETURNING id AS Id, made_at AS MadeAt, named AS IsNamed
            """, new { id, userId, body, isNamed, offers, count = offers.Length, mark, since }, saving);
        await saving.CommitAsync();
        return link;
    }

    /// <returns>The id of the link that was deleted, or null when there was none.</returns>
    private async Task<string?> DeleteLinkAsync(string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<string>("DELETE FROM shortlist_link WHERE user_id = @userId RETURNING id", new { userId });
    }

    /// <summary>A shared table, for anybody who has its id. Reading it keeps it for another 90 days.</summary>
    private async Task<LinkRow?> ReadLinkAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<LinkRow>("UPDATE shortlist_link SET seen_at = now() WHERE id = @id RETURNING body::text AS Body, user_id = @userId AS IsMine", new { id, userId });
    }

    /// <summary>"Delete my data". Only the counts of today and yesterday stay, or deleting would lift the limit.</summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is kept after this, by any instance.</param>
    /// <returns>The id of the link that was deleted, or null.</returns>
    private async Task<string?> DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("INSERT INTO shortlist_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(shortlist_forgotten.at, EXCLUDED.at)", new { mark, at }, deleting);
        var link = await db.QueryFirstOrDefaultAsync<string>("DELETE FROM shortlist_link WHERE user_id = @userId RETURNING id", new { userId }, deleting);
        await db.ExecuteAsync("DELETE FROM shortlist_board WHERE user_id = @userId; DELETE FROM shortlist_offer WHERE user_id = @userId", new { userId }, deleting);
        await deleting.CommitAsync();
        return link;
    }

    /// <summary>Deletes the offers, comparisons and links that nobody has opened for 90 days, the counts from before yesterday, and the marks of deletions that are older than a day.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM shortlist_used WHERE day < current_date - 1;
            DELETE FROM shortlist_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM shortlist_offer WHERE seen_at < now() - interval '90 days';
            DELETE FROM shortlist_board WHERE seen_at < now() - interval '90 days';
            DELETE FROM shortlist_link WHERE seen_at < now() - interval '90 days';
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
