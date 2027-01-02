// What the app keeps, all of it in the database and none of it in files that carry a person's id:
//   footnote_doc        the words of a document that a person added, paragraph by paragraph. The file itself is not kept. Whose: that person's. Nobody else ever reads it.
//   footnote_answer     an answer: the question, the sentences, and for each footnote the quoted words. Whose: that person's.
//                       Nobody else reads it unless its owner gave it a link (shared), and then with the names of its documents only when those passed their own check (named).
//                       docs holds the ids of the person's documents it quotes, so that it goes when one of them goes.
//   footnote_used       how much a person has used today and yesterday of what costs money. Whose: that person's.
//   footnote_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old. The statements that save a document
//                       or an answer check it, so nothing that began before a deletion is written after it. Whose: nobody's; it holds no id.
public partial class FootnoteApp
{
    // When the database is slow, a page waits at most this long and then says that it can't be read right now
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    /// <summary>A person keeps this many documents. One more is refused until one is deleted.</summary>
    private const int MostDocs = 5;

    /// <summary>This many of a person's newest answers are kept. An older one is deleted unless it has a link.</summary>
    private const int MostAnswers = 30;

    private readonly Keeping _keeping = new();

    /// <summary>A document in its owner's list.</summary>
    private sealed record DocCard(string Id, string Name, int Pages);

    /// <summary>An answer in its owner's list.</summary>
    private sealed record AnswerCard(string Id, string Question, DateTime MadeAt, bool IsShared);

    private sealed record AnswerRow(string Answer, bool IsShared, bool IsMine, bool IsNamed);

    private sealed record DocRow(string Name, int Pages, string Body);

    private enum Saved
    {
        Kept,

        /// <summary>The person deleted their data after this began, so nothing is kept.</summary>
        Forgotten,

        /// <summary>The person has as many documents as they may keep, or a document that the answer quotes is gone.</summary>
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
                    CREATE TABLE IF NOT EXISTS footnote_doc (id text PRIMARY KEY, user_id text NOT NULL, name text NOT NULL, pages integer NOT NULL, chars integer NOT NULL, body jsonb NOT NULL,
                        made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS footnote_doc_user ON footnote_doc (user_id, made_at);
                    CREATE TABLE IF NOT EXISTS footnote_answer (id text PRIMARY KEY, user_id text NOT NULL, question text NOT NULL, answer jsonb NOT NULL, docs text[] NOT NULL, shared boolean NOT NULL DEFAULT false,
                        made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS footnote_answer_user ON footnote_answer (user_id, made_at DESC);
                    CREATE TABLE IF NOT EXISTS footnote_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS footnote_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
                    ALTER TABLE footnote_answer ADD COLUMN IF NOT EXISTS named boolean NOT NULL DEFAULT false;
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
            INSERT INTO footnote_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = footnote_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    private const string IsForgotten = "EXISTS (SELECT 1 FROM footnote_forgotten f WHERE f.mark = @mark AND f.at >= @since)";

    /// <param name="since">When the file began to arrive, or the text was pasted.</param>
    /// <returns>An attempt that follows one whose answer was lost finds the row already there, and that is a kept document too.</returns>
    private async Task<Saved> SaveDocAsync(string userId, Doc doc, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync($"""
            INSERT INTO footnote_doc (id, user_id, name, pages, chars, body) SELECT @id, @userId, @name, @pages, @chars, @body::jsonb
            WHERE NOT {IsForgotten} AND (SELECT count(*) FROM footnote_doc WHERE user_id = @userId) < @most
            ON CONFLICT (id) DO NOTHING
            """, new { id = doc.Id, userId, name = doc.Name, pages = doc.Pages, chars = doc.Chars, body = JsonSerializer.Serialize(doc.Blocks, Stored.Json), mark, since, most = MostDocs }, saving);
        var isKept = await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM footnote_doc WHERE id = @id AND user_id = @userId)", new { id = doc.Id, userId }, saving);
        var isForgotten = !isKept && await db.QueryFirstAsync<bool>($"SELECT {IsForgotten}", new { mark, since }, saving);
        await saving.CommitAsync();
        return isKept ? Saved.Kept : isForgotten ? Saved.Forgotten : Saved.Refused;
    }

    private async Task<IReadOnlyList<DocCard>> ReadDocsAsync(string userId)
    {
        await using var db = await OpenAsync();
        return [.. await db.QueryAsync<DocCard>("SELECT id AS Id, name AS Name, pages AS Pages FROM footnote_doc WHERE user_id = @userId ORDER BY made_at, id LIMIT @most", new { userId, most = MostDocs })];
    }

    /// <summary>A document, for its owner alone. Reading it keeps it for another 90 days.</summary>
    private async Task<Doc?> ReadDocAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<DocRow>("UPDATE footnote_doc SET seen_at = now() WHERE id = @id AND user_id = @userId RETURNING name AS Name, pages AS Pages, body::text AS Body", new { id, userId });
        return row == null ? null : new Doc(id, row.Name, row.Pages, JsonSerializer.Deserialize<List<Block>>(row.Body, Stored.Json) ?? []);
    }

    /// <summary>Deletes a document and every answer that quotes it, links included. It takes the person's lock, as saving an answer does, so an answer that quotes the document is not saved while it is being deleted.</summary>
    /// <returns>The ids of the deleted answers that had a link, so that pages which show them can be told.</returns>
    private async Task<IReadOnlyList<string>> DeleteDocRowsAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        await db.ExecuteAsync(LockPerson, new { mark = Stored.Mark(userId) }, deleting);
        List<string> shared = [.. await db.QueryAsync<string>("DELETE FROM footnote_answer WHERE user_id = @userId AND @id = ANY(docs) RETURNING CASE WHEN shared THEN id ELSE '' END", new { id, userId }, deleting)];
        await db.ExecuteAsync("DELETE FROM footnote_doc WHERE id = @id AND user_id = @userId", new { id, userId }, deleting);
        await deleting.CommitAsync();
        return [.. shared.Where(a => a.Length > 0)];
    }

    /// <param name="docs">The person's own documents that the answer quotes. An answer is kept only while all of them are there.</param>
    /// <param name="since">When the question was asked, or for a spoken one when the press ended.</param>
    private async Task<Saved> SaveAnswerAsync(string id, string userId, Answer answer, string[] docs, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync($"""
            INSERT INTO footnote_answer (id, user_id, question, answer, docs) SELECT @id, @userId, @question, @json::jsonb, @docs
            WHERE NOT {IsForgotten} AND (SELECT count(*) FROM footnote_doc WHERE user_id = @userId AND id = ANY(@docs)) = @count
            ON CONFLICT (id) DO NOTHING
            """, new { id, userId, question = answer.Question, json = JsonSerializer.Serialize(answer, Stored.Json), docs, count = docs.Length, mark, since }, saving);
        var isKept = await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM footnote_answer WHERE id = @id AND user_id = @userId)", new { id, userId }, saving);
        var isForgotten = !isKept && await db.QueryFirstAsync<bool>($"SELECT {IsForgotten}", new { mark, since }, saving);

        // Only the newest answers are kept. One that has a link stays until its owner takes the link back
        await db.ExecuteAsync("""
            DELETE FROM footnote_answer WHERE user_id = @userId AND NOT shared AND id NOT IN (SELECT id FROM footnote_answer WHERE user_id = @userId ORDER BY made_at DESC LIMIT @most)
            """, new { userId, most = MostAnswers }, saving);
        await saving.CommitAsync();
        return isKept ? Saved.Kept : isForgotten ? Saved.Forgotten : Saved.Refused;
    }

    /// <summary>An answer as its owner or, when it has a link, anybody may read it. Reading it keeps it for another 90 days, and with it the documents it quotes: an answer goes when one of them does,
    /// so a link that people open would stop working when its owner had not opened the document for 90 days.</summary>
    private async Task<AnswerRow?> ReadAnswerAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<AnswerRow>("""
            WITH read AS (UPDATE footnote_answer SET seen_at = now() WHERE id = @id AND (shared OR user_id = @userId) RETURNING answer::text AS answer, shared, user_id, named, docs),
                 kept AS (UPDATE footnote_doc SET seen_at = now() WHERE id IN (SELECT unnest(docs) FROM read) RETURNING 1)
            SELECT answer AS Answer, shared AS IsShared, user_id = @userId AS IsMine, named AS IsNamed FROM read
            """, new { id, userId });
    }

    private async Task<IReadOnlyList<AnswerCard>> ReadAnswersAsync(string userId)
    {
        await using var db = await OpenAsync();
        return [.. await db.QueryAsync<AnswerCard>("SELECT id AS Id, question AS Question, made_at AS MadeAt, shared AS IsShared FROM footnote_answer WHERE user_id = @userId ORDER BY made_at DESC LIMIT 12", new { userId })];
    }

    /// <param name="isNamed">Whether a reader of the link sees the names of the documents.</param>
    /// <returns>False when the answer is not this person's or is gone.</returns>
    private async Task<bool> SetSharedAsync(string id, string userId, bool isShared, bool isNamed)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("UPDATE footnote_answer SET shared = @isShared, named = @isNamed, seen_at = now() WHERE id = @id AND user_id = @userId", new { id, userId, isShared, isNamed = isShared && isNamed }) > 0;
    }

    /// <summary>"Delete my data". Only the counts of today and yesterday stay, or deleting would lift the limit.</summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is kept after this, by any instance.</param>
    /// <returns>The ids of the deleted answers that had a link.</returns>
    private async Task<IReadOnlyList<string>> DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("INSERT INTO footnote_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(footnote_forgotten.at, EXCLUDED.at)", new { mark, at }, deleting);
        List<string> shared = [.. await db.QueryAsync<string>("DELETE FROM footnote_answer WHERE user_id = @userId RETURNING CASE WHEN shared THEN id ELSE '' END", new { userId }, deleting)];
        await db.ExecuteAsync("DELETE FROM footnote_doc WHERE user_id = @userId", new { userId }, deleting);
        await deleting.CommitAsync();
        return [.. shared.Where(a => a.Length > 0)];
    }

    /// <summary>Deletes the documents and answers that nobody has opened for 90 days, the answers that quote a document that is gone, the counts from before yesterday, and the marks of deletions that are older than a day.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM footnote_used WHERE day < current_date - 1;
            DELETE FROM footnote_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM footnote_doc WHERE seen_at < now() - interval '90 days';
            DELETE FROM footnote_answer a WHERE a.seen_at < now() - interval '90 days' OR EXISTS (SELECT 1 FROM unnest(a.docs) d WHERE NOT EXISTS (SELECT 1 FROM footnote_doc WHERE id = d));
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
