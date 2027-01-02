// What the app keeps:
//   goodform_person     when a person read the notice, whether the voice is off, and when they last came. Whose: that person's.
//   goodform_set        a finished set by camera: its numbers, the joint positions of its best and its worst rep, and the coach's
//                       words about it once they were checked. Whose: the one who did it. No picture is ever part of it.
//   goodform_used       how much of what costs money a person has used today. Whose: that person's.
//   goodform_deleted    when somebody last deleted their data, under a hash of their id (Ids.Mark), so that a set begun before it
//                       is never saved afterwards, in any instance. Whose: nobody's, because it holds no id. It is kept for two
//                       days, which is far longer than a set can take.
public partial class GoodFormApp
{
    /// <summary>The newest sets of a person that are kept. An older one is deleted when a new one is saved, and the page says so.</summary>
    private const int MostSets = 30;

    private static readonly JsonSerializerOptions Stored = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private sealed record SetRow(string Id, string UserId, string Movement, DateTime At, DateTime BegunAt, string Review, byte[] Best, byte[] Worst, string? Words, bool IsShared);

    private sealed record PastRow(string Id, string Movement, DateTime At, int Reps, int Score, double Held);

    private sealed record FactRow(string? Main, int Score, int Reps);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenAsync();

        // goodform_forgotten is the table of deletions as earlier builds had it, with the user ids themselves. It goes, and its two days of notes with it
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS goodform_person (
                user_id text PRIMARY KEY, agreed_at timestamptz, is_muted boolean NOT NULL DEFAULT false, seen_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS goodform_set (
                id text PRIMARY KEY, user_id text NOT NULL, movement text NOT NULL, at timestamptz NOT NULL DEFAULT now(), begun_at timestamptz NOT NULL,
                seen_at timestamptz NOT NULL DEFAULT now(), reps integer NOT NULL, score integer NOT NULL, held double precision NOT NULL, main text,
                review jsonb NOT NULL, best bytea NOT NULL, worst bytea NOT NULL, words jsonb, is_shared boolean NOT NULL DEFAULT false);
            CREATE INDEX IF NOT EXISTS goodform_set_owner ON goodform_set (user_id, at);
            CREATE TABLE IF NOT EXISTS goodform_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            CREATE TABLE IF NOT EXISTS goodform_deleted (mark text PRIMARY KEY, at timestamptz NOT NULL);
            DROP TABLE IF EXISTS goodform_forgotten;
            """);
    }

    /// <summary>Notes that the person was here, and reads what they have set.</summary>
    private async Task<(bool HasAgreed, bool IsMuted)> PersonAsync(string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<(bool, bool)>("""
            INSERT INTO goodform_person (user_id) VALUES (@userId)
            ON CONFLICT (user_id) DO UPDATE SET seen_at = now() RETURNING agreed_at IS NOT NULL, is_muted
            """, new { userId });
    }

    private async Task SaveAgreedAsync(string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO goodform_person (user_id, agreed_at) VALUES (@userId, now())
            ON CONFLICT (user_id) DO UPDATE SET agreed_at = COALESCE(goodform_person.agreed_at, now())
            """, new { userId });
    }

    private async Task SaveMuteAsync(string userId, bool isMuted)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO goodform_person (user_id, is_muted) VALUES (@userId, @isMuted)
            ON CONFLICT (user_id) DO UPDATE SET is_muted = @isMuted
            """, new { userId, isMuted });
    }

    /// <summary>Saves a finished set, unless its person deleted their data after it began. Saving it again changes nothing.</summary>
    /// <returns>Whether it is saved, and how many older sets were deleted to keep the newest <see cref="MostSets"/>.</returns>
    private async Task<(bool IsSaved, int Trimmed)> SaveSetAsync(string userId, ShownSet set)
    {
        await using var db = await OpenAsync();
        await using var transaction = await db.BeginTransactionAsync();

        // One at a time for each person, so that a deletion is either before this save or after it, in whichever instance it runs
        await db.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@userId, 0))", new { userId }, transaction);
        var review = set.Review;
        await db.ExecuteAsync("""
            INSERT INTO goodform_set (id, user_id, movement, at, begun_at, reps, score, held, main, review, best, worst, words)
            SELECT @Id, @userId, @movement, @at, @begunAt, @reps, @Score, @Held, @main, @json::jsonb, @Best, @Worst, @words::jsonb
            WHERE NOT EXISTS (SELECT 1 FROM goodform_deleted WHERE mark = @mark AND at >= @begunAt)
            ON CONFLICT (id) DO NOTHING
            """, new
        {
            set.Id, userId, mark = Ids.Mark(userId), movement = review.Movement.ToString(), at = set.At.UtcDateTime, begunAt = set.BegunAt.UtcDateTime, reps = review.Reps.Count, review.Score, review.Held,
            main = review.Main?.ToString(), json = JsonSerializer.Serialize(review, Stored), set.Best, set.Worst,

            // The coach's words are there already when a set is saved on a later try
            words = set.Words == null ? null : JsonSerializer.Serialize(set.Words, Stored),
        }, transaction);
        var isSaved = await db.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM goodform_set WHERE id = @Id AND user_id = @userId)", new { set.Id, userId }, transaction);
        var trimmed = await db.ExecuteAsync("""
            DELETE FROM goodform_set WHERE user_id = @userId AND id NOT IN (SELECT id FROM goodform_set WHERE user_id = @userId ORDER BY at DESC LIMIT @most)
            """, new { userId, most = MostSets }, transaction);
        await transaction.CommitAsync();
        return (isSaved, trimmed);
    }

    /// <summary>Adds the coach's words to a saved set, if it is still there.</summary>
    private async Task SaveWordsAsync(string userId, string id, Debrief words)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("UPDATE goodform_set SET words = @json::jsonb WHERE id = @id AND user_id = @userId", new { id, userId, json = JsonSerializer.Serialize(words, Stored) });
    }

    /// <summary>A person's sets, the newest first. Looking at them counts as using them.</summary>
    private async Task<IReadOnlyList<PastSet>> PastAsync(string userId)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<PastRow>("""
            WITH seen AS (UPDATE goodform_set SET seen_at = now() WHERE user_id = @userId RETURNING id, movement, at, reps, score, held)
            SELECT id AS Id, movement AS Movement, at AS At, reps AS Reps, score AS Score, held AS Held FROM seen ORDER BY at DESC
            """, new { userId });
        return [.. rows.Where(r => Enum.TryParse<Movement>(r.Movement, out _)).Select(r => new PastSet(r.Id, Enum.Parse<Movement>(r.Movement), new DateTimeOffset(r.At, TimeSpan.Zero), r.Reps, r.Score, r.Held))];
    }

    /// <summary>What a person's last sets of a movement came to, the newest first, for the coach's greeting.</summary>
    private async Task<IReadOnlyList<FactRow>> LastSetsAsync(string userId, Movement movement)
    {
        await using var db = await OpenAsync();
        return [.. await db.QueryAsync<FactRow>(
            "SELECT main AS Main, score AS Score, reps AS Reps FROM goodform_set WHERE user_id = @userId AND movement = @movement ORDER BY at DESC LIMIT 3", new { userId, movement = movement.ToString() })];
    }

    /// <summary>A saved set, for the one who did it or, when it is shared, for anybody.</summary>
    /// <returns>Null when there is no such set for this person, or when it can't be read as a set.</returns>
    private async Task<ShownSet?> FindSetAsync(string id, string userId)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<SetRow>("""
            UPDATE goodform_set SET seen_at = now() WHERE id = @id AND (user_id = @userId OR is_shared)
            RETURNING id AS Id, user_id AS UserId, movement AS Movement, at AS At, begun_at AS BegunAt, review::text AS Review, best AS Best, worst AS Worst, words::text AS Words, is_shared AS IsShared
            """, new { id, userId });

        if (row == null)
        {
            return null;
        }

        try
        {
            var review = JsonSerializer.Deserialize<SetReview>(row.Review, Stored)!;
            var words = row.Words == null ? null : JsonSerializer.Deserialize<Debrief>(row.Words, Stored);
            return new ShownSet(
                row.Id, row.UserId, review, row.Best, row.Worst, row.UserId == userId, row.IsShared, false, "yes", words == null ? "none" : "ready", words,
                new DateTimeOffset(row.At, TimeSpan.Zero), new DateTimeOffset(row.BegunAt, TimeSpan.Zero));
        }
        catch (JsonException e)
        {
            Log.Instance.Error($"Set {Ids.Short(id)} is saved in a form that can't be read: {e.GetType().Name}");
            return null;
        }
    }

    /// <returns>Whether there was such a set of this person.</returns>
    private async Task<bool> SaveSharedAsync(string userId, string id, bool isShared)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("UPDATE goodform_set SET is_shared = @isShared WHERE id = @id AND user_id = @userId", new { id, userId, isShared }) > 0;
    }

    private async Task DeleteSetRowAsync(string userId, string id)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM goodform_set WHERE id = @id AND user_id = @userId", new { id, userId });
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>How many the person has used today, this one included.</returns>
    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO goodform_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = goodform_used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
    }

    /// <summary>Deletes what is kept about a person, and notes when, so that no set begun before now is saved later.
    /// What they have used today stays: deleting it would give them a new day.</summary>
    private async Task DeletePersonAsync(string userId, DateTimeOffset now)
    {
        await using var db = await OpenAsync();
        await using var transaction = await db.BeginTransactionAsync();
        await db.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@userId, 0))", new { userId }, transaction);
        await db.ExecuteAsync("""
            INSERT INTO goodform_deleted (mark, at) VALUES (@mark, @at)
            ON CONFLICT (mark) DO UPDATE SET at = GREATEST(goodform_deleted.at, @at);
            DELETE FROM goodform_set WHERE user_id = @userId;
            DELETE FROM goodform_person WHERE user_id = @userId;
            """, new { userId, mark = Ids.Mark(userId), at = now.UtcDateTime }, transaction);
        await transaction.CommitAsync();
    }

    /// <summary>The people among these who have deleted their data, and when.</summary>
    private async Task<IReadOnlyDictionary<string, DateTimeOffset>> ForgottenAsync(string[] userIds)
    {
        await using var db = await OpenAsync();
        var people = userIds.Distinct().ToDictionary(Ids.Mark);
        var rows = await db.QueryAsync<(string Mark, DateTime At)>("SELECT mark, at FROM goodform_deleted WHERE mark = ANY(@marks)", new { marks = people.Keys.ToArray() });
        return rows.ToDictionary(r => people[r.Mark], r => new DateTimeOffset(r.At, TimeSpan.Zero));
    }

    /// <summary>Deletes the sets nobody has looked at for 90 days, what people set who have not come for 90 days, and the counts and deletion notes of earlier days.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM goodform_used WHERE day < current_date - 1;
            DELETE FROM goodform_deleted WHERE at < now() - interval '2 days';
            DELETE FROM goodform_set WHERE seen_at < now() - interval '90 days';
            DELETE FROM goodform_person WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
