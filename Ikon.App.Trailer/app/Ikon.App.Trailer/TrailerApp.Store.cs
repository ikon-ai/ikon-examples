// What the app keeps in its database:
//   trailer_film   one row for each film: whose it is, when it was last opened and whether it was finished. The film itself is in the files.
//                  Whose: the maker's.
//                  Not declared as personal data, because EraseAsync reads the rows to find the files before it deletes them.
//   trailer_use    what a person has used today of what costs money. Whose: that person's.
//   trailer_gone   when somebody deleted their data, under a hash of their id, for a week. Nobody's.
public partial class TrailerApp
{
    private async Task<DbConnection> OpenDbAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenDbAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS trailer_film (id text PRIMARY KEY, user_id text NOT NULL, opened_at timestamptz NOT NULL DEFAULT now());
            ALTER TABLE trailer_film ADD COLUMN IF NOT EXISTS is_made boolean NOT NULL DEFAULT true;
            CREATE INDEX IF NOT EXISTS trailer_film_user ON trailer_film (user_id);
            CREATE TABLE IF NOT EXISTS trailer_use (user_id text NOT NULL, day text NOT NULL, used jsonb NOT NULL, PRIMARY KEY (user_id, day));
            CREATE TABLE IF NOT EXISTS trailer_gone (who text PRIMARY KEY, at timestamptz NOT NULL);
            """);
    }

    /// <summary>
    /// Counts something against the person's day before it is made. The row is locked while the rule is asked, so two pages of one person can't
    /// both take the last one. "Delete my data" leaves the row, because deleting it would let the person start the day's limit again.
    /// </summary>
    /// <returns>False when one of the parts is used up, and then nothing is counted.</returns>
    private async Task<bool> TakeAsync(string userId, params (Part What, int Count)[] wants)
    {
        var day = Allowance.DayOf(DateTimeOffset.UtcNow);
        await using var db = await OpenDbAsync();
        await using var change = await db.BeginTransactionAsync();
        await db.ExecuteAsync("INSERT INTO trailer_use (user_id, day, used) VALUES (@userId, @day, '{}'::jsonb) ON CONFLICT (user_id, day) DO NOTHING", new { userId, day }, change);
        var used = await db.QueryFirstAsync<string>("SELECT used::text FROM trailer_use WHERE user_id = @userId AND day = @day FOR UPDATE", new { userId, day }, change);

        if (Allowance.Take(JsonSerializer.Deserialize<Dictionary<string, int>>(used) ?? [], wants) is not { } after)
        {
            return false;
        }

        await db.ExecuteAsync("UPDATE trailer_use SET used = @after::jsonb WHERE user_id = @userId AND day = @day", new { userId, day, after = JsonSerializer.Serialize(after) }, change);
        await change.CommitAsync();
        return true;
    }

    /// <summary>The database's clock, which every instance of the app shares.</summary>
    private async Task<DateTimeOffset> NowAsync()
    {
        await using var db = await OpenDbAsync();
        return FromSeconds(await db.ExecuteScalarAsync<double>("SELECT extract(epoch FROM now())::float8"));
    }

    private static DateTimeOffset FromSeconds(double seconds) => DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000));

    private static string GoneKey(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"trailer-gone:{userId}")));

    /// <returns>When this person last deleted their data, or null.</returns>
    private async Task<DateTimeOffset?> ErasedAtAsync(string userId)
    {
        await using var db = await OpenDbAsync();
        var at = await db.ExecuteScalarAsync<double?>("SELECT extract(epoch FROM at)::float8 FROM trailer_gone WHERE who = @who", new { who = GoneKey(userId) });
        return at is { } seconds ? FromSeconds(seconds) : null;
    }

    /// <param name="isMade">False for a film whose making begins now, which has files before it has a <c>film.json</c>. A film that was made stays made.</param>
    private async Task RegisterAsync(string id, string userId, bool isMade)
    {
        await using var db = await OpenDbAsync();
        await db.ExecuteAsync("""
            INSERT INTO trailer_film (id, user_id, is_made) VALUES (@id, @userId, @isMade)
            ON CONFLICT (id) DO UPDATE SET is_made = trailer_film.is_made OR EXCLUDED.is_made WHERE trailer_film.user_id = EXCLUDED.user_id
            """, new { id, userId, isMade });
    }

    private async Task UnregisterAsync(string id)
    {
        await using var db = await OpenDbAsync();
        await db.ExecuteAsync("DELETE FROM trailer_film WHERE id = @id", new { id });
    }

    /// <summary>Notes that a film was opened, so that it is not deleted as unused. It writes at most once a day for each film.</summary>
    private async Task OpenedAsync(string id)
    {
        await using var db = await OpenDbAsync();
        await db.ExecuteAsync("UPDATE trailer_film SET opened_at = now() WHERE id = @id AND opened_at < now() - interval '1 day'", new { id });
    }

    private async Task<HashSet<string>> FilmsOfAsync(string userId)
    {
        await using var db = await OpenDbAsync();
        return [.. await db.QueryAsync<string>("SELECT id FROM trailer_film WHERE user_id = @userId", new { userId })];
    }

    /// <summary>
    /// Deletes every film of a person, with its files, for "Delete my data" and for a deleted account. The mark comes first, so a film that is
    /// being made at this moment is not saved afterwards (<see cref="Film.MayBeKept"/>).
    /// </summary>
    private async Task EraseAsync(string userId)
    {
        await using (var db = await OpenDbAsync())
        {
            await db.ExecuteAsync("INSERT INTO trailer_gone (who, at) VALUES (@who, now()) ON CONFLICT (who) DO UPDATE SET at = now()", new { who = GoneKey(userId) });
        }

        foreach (var id in await FilmsOfAsync(userId))
        {
            await DeleteFilesAsync(id);
        }

        // Films from before the table are all in one folder
        await app.Files.Private.DeleteFolderAsync($"made/{OldHomeOf(userId)}", permanently: true);
        await app.Files.Public.DeleteFolderAsync($"made/{OldHomeOf(userId)}", permanently: true);

        // A film that is being made at this moment can write more files before it notices. Its row stays, without the person, so that the
        // daily clean-up finds those files if the instance stops first
        await using (var db = await OpenDbAsync())
        {
            await db.ExecuteAsync("DELETE FROM trailer_film WHERE user_id = @userId AND is_made; UPDATE trailer_film SET user_id = '' WHERE user_id = @userId", new { userId });
        }
    }

    /// <summary>
    /// Deletes the films that nobody has opened for 90 days, the files of films whose making was cut off, and the counts and marks of past days.
    /// </summary>
    [Scheduled(Daily = "04:10", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        var now = await NowAsync();
        List<string> old;
        List<string> cutOff;

        await using (var db = await OpenDbAsync())
        {
            old = [.. await db.QueryAsync<string>("SELECT id FROM trailer_film WHERE opened_at < now() - @Lifetime", new { Film.Lifetime })];

            // The row of a film that is being made is written before its first file, and opened_at is that moment until the film is saved
            cutOff = [.. await db.QueryAsync<string>("SELECT id FROM trailer_film WHERE NOT is_made AND opened_at < now() - @LongestMaking", new { Film.LongestMaking })];
        }

        // A film made before this table existed has no row until its maker opens the app again. For such a film the date of its file is used instead
        var known = old.Count == 0 ? null : old.ToHashSet();

        foreach (var file in await app.Files.Private.ListAsync("made"))
        {
            var parts = file.Path.Split('/');

            if (!file.IsShipped && parts is ["made", var home, var number, FilmFile] && file.LastModified is { } written && Film.IsOver(written, now))
            {
                var id = $"{home}-{number}";

                if (known?.Contains(id) != true && !await IsRegisteredAsync(id))
                {
                    old.Add(id);
                }
            }
        }

        foreach (var id in old.Concat(cutOff.Except(old)))
        {
            await DeleteFilesAsync(id);
            await UnregisterAsync(id);
        }

        await using (var db = await OpenDbAsync())
        {
            await db.ExecuteAsync("DELETE FROM trailer_use WHERE day < @day; DELETE FROM trailer_gone WHERE at < now() - interval '7 days'", new { day = Allowance.DayOf(now.AddDays(-1)) });
        }

        if (old.Count > 0)
        {
            Log.Instance.Info($"Deleted {old.Count} trailers that nobody opened for {Film.Lifetime.Days} days");
        }

        if (cutOff.Count > 0)
        {
            Log.Instance.Info($"Deleted the files of {cutOff.Count} trailers whose making was cut off");
        }
    }

    private async Task<bool> IsRegisteredAsync(string id)
    {
        await using var db = await OpenDbAsync();
        return await db.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM trailer_film WHERE id = @id)", new { id });
    }
}
