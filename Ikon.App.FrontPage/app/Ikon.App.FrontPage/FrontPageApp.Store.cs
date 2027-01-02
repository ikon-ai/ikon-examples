// What the app keeps, all of it in the database and none of it in files that carry a person's id:
//   frontpage_story      a story, and beside it the file it was made from. Whose: that person's. Nobody else reads the story unless its owner gave it a link (shared),
//                        and nobody else ever reads the file.
//   frontpage_used       how much a person has used today and yesterday of what costs money. Whose: that person's.
//   frontpage_forgotten  when somebody last deleted their data, under a hash of their id, until the first night after it is a day old. The statement that saves a story checks it,
//                        so a file that began to arrive before a deletion leaves nothing behind. Whose: nobody's; it holds no id.
public partial class FrontPageApp
{
    // When the database is slow, a page waits at most this long and then says that the story can't be read right now
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    /// <summary>A person keeps this many stories. One more is refused until one is deleted.</summary>
    private const int MostStories = 12;

    private readonly Keeping _keeping = new();

    /// <summary>A story in its owner's list.</summary>
    private sealed record Card(string Id, string Name, string Title, DateTime MadeAt, bool IsShared);

    private sealed record StoryRow(string Story, int Version, bool IsShared, bool IsMine, string Name);

    private sealed record FileRow(byte[] File, string Ext);

    private enum Saved
    {
        Kept,

        /// <summary>The person deleted their data after the file arrived, so nothing is kept.</summary>
        Forgotten,

        /// <summary>The person has as many stories as they may keep.</summary>
        Full,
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
                    CREATE TABLE IF NOT EXISTS frontpage_story (id text PRIMARY KEY, user_id text NOT NULL, name text NOT NULL, title text NOT NULL, story jsonb NOT NULL, file bytea NOT NULL, ext text NOT NULL,
                        version integer NOT NULL DEFAULT 1, shared boolean NOT NULL DEFAULT false, made_at timestamptz NOT NULL DEFAULT now(), seen_at timestamptz NOT NULL DEFAULT now());
                    CREATE INDEX IF NOT EXISTS frontpage_story_user ON frontpage_story (user_id, made_at DESC);
                    CREATE TABLE IF NOT EXISTS frontpage_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                    CREATE TABLE IF NOT EXISTS frontpage_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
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
            INSERT INTO frontpage_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = frontpage_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    /// <param name="since">When the file began to arrive.</param>
    /// <returns>An attempt that follows one whose answer was lost finds the row already there, and that is a kept story too.</returns>
    private async Task<Saved> SaveStoryAsync(string id, string userId, string name, Story story, byte[] file, string ext, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        await db.ExecuteAsync("""
            INSERT INTO frontpage_story (id, user_id, name, title, story, file, ext) SELECT @id, @userId, @name, @title, @json::jsonb, @file, @ext
            WHERE NOT EXISTS (SELECT 1 FROM frontpage_forgotten f WHERE f.mark = @mark AND f.at >= @since)
              AND (SELECT count(*) FROM frontpage_story WHERE user_id = @userId) < @most
            ON CONFLICT (id) DO NOTHING
            """, new { id, userId, name, title = story.Title, json = JsonSerializer.Serialize(story, Stored.Json), file, ext, mark, since, most = MostStories }, saving);
        var isKept = await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM frontpage_story WHERE id = @id AND user_id = @userId)", new { id, userId }, saving);
        var isForgotten = !isKept && await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM frontpage_forgotten f WHERE f.mark = @mark AND f.at >= @since)", new { mark, since }, saving);
        await saving.CommitAsync();
        return isKept ? Saved.Kept : isForgotten ? Saved.Forgotten : Saved.Full;
    }

    /// <summary>A story as its owner or, when it has a link, anybody may read it. Reading it keeps it for another 90 days.</summary>
    private async Task<StoryRow?> ReadStoryAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<StoryRow>("""
            UPDATE frontpage_story SET seen_at = now() WHERE id = @id AND (shared OR user_id = @userId)
            RETURNING story::text AS Story, version AS Version, shared AS IsShared, user_id = @userId AS IsMine, CASE WHEN user_id = @userId THEN name ELSE '' END AS Name
            """, new { id, userId });
    }

    /// <summary>The file of a story, for its owner alone.</summary>
    private async Task<FileRow?> ReadFileAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<FileRow>("SELECT file AS File, ext AS Ext FROM frontpage_story WHERE id = @id AND user_id = @userId", new { id, userId });
    }

    private async Task<IReadOnlyList<Card>> ReadMineAsync(string userId)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<Card>("""
            SELECT id AS Id, name AS Name, title AS Title, made_at AS MadeAt, shared AS IsShared FROM frontpage_story WHERE user_id = @userId ORDER BY made_at DESC LIMIT @most
            """, new { userId, most = MostStories });
        return [.. rows];
    }

    /// <summary>Puts a new wording in place of the one that the page showed when it asked. A new wording has no link, because nobody has checked it.</summary>
    /// <returns>Whether the story had a link, which it has now lost. Null when the story has changed or gone since, and nothing was replaced.</returns>
    private async Task<bool?> ReplaceStoryAsync(string id, string userId, int version, Story story)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<bool?>("""
            WITH before AS (SELECT shared FROM frontpage_story WHERE id = @id AND user_id = @userId AND version = @version FOR UPDATE)
            UPDATE frontpage_story s SET story = @json::jsonb, title = @title, version = s.version + 1, shared = false, seen_at = now() FROM before
            WHERE s.id = @id AND s.user_id = @userId AND s.version = @version RETURNING before.shared
            """, new { id, userId, version, title = story.Title, json = JsonSerializer.Serialize(story, Stored.Json) });
    }

    /// <returns>False when the story is not this person's, is gone, or is no longer the wording that was checked.</returns>
    private async Task<bool> SetSharedAsync(string id, string userId, int? version, bool isShared)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("UPDATE frontpage_story SET shared = @isShared, seen_at = now() WHERE id = @id AND user_id = @userId AND (@version::integer IS NULL OR version = @version)", new { id, userId, version, isShared }) > 0;
    }

    private async Task<bool> DeleteStoryAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("DELETE FROM frontpage_story WHERE id = @id AND user_id = @userId", new { id, userId }) > 0;
    }

    /// <summary>"Delete my data". Only the counts of today and yesterday stay, or deleting would lift the limit.</summary>
    /// <param name="at">When the person asked for it. No file of theirs that arrived before is kept after this, by any instance.</param>
    private async Task DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO frontpage_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(frontpage_forgotten.at, EXCLUDED.at);
            DELETE FROM frontpage_story WHERE user_id = @userId;
            """, new { userId, mark, at }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes the stories, with their files, that nobody has opened for 90 days, the counts from before yesterday, and the marks of deletions that are older than a day. No file that arrived before such a deletion can still be on its way to a story.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM frontpage_used WHERE day < current_date - 1;
            DELETE FROM frontpage_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM frontpage_story WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
