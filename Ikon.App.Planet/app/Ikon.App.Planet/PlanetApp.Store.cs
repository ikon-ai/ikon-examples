using Planet.Fusion;
using Planet.Rooms;

// What the app keeps in its database:
//   planet_used     how much of what costs money a person has used today. Whose: that person's.
//   planet_edition  one row: the day's stories as every room shows them, and the captions already
//                   written for them. Nobody's: nothing in it comes from a visitor.
public partial class PlanetApp
{
    private sealed record StoredEdition(long Version, string? Stories, bool HasNews, DateTime WrittenAt, DateTime RefreshedAt);

    // Started in Main. If it failed, everything that needs a table fails with it: asking is refused
    // because the use cannot be counted, and the stories come once an instance starts with the database back.
    private Task _tables = Task.CompletedTask;

    private async Task<DbConnection> OpenAsync()
    {
        await _tables;
        return await ConnectAsync();
    }

    private async Task<DbConnection> ConnectAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await ConnectAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS planet_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            CREATE TABLE IF NOT EXISTS planet_edition (
                id integer PRIMARY KEY, version bigint NOT NULL DEFAULT 0, stories jsonb NOT NULL DEFAULT '[]', drafts jsonb NOT NULL DEFAULT '[]', has_news boolean NOT NULL DEFAULT false,
                written_at timestamptz NOT NULL DEFAULT 'epoch', refreshed_at timestamptz NOT NULL DEFAULT 'epoch', claimed_until timestamptz);
            INSERT INTO planet_edition (id) VALUES (1) ON CONFLICT DO NOTHING;
            """);
    }

    // Counts one more of what costs money, in the same statement that reads the count, so two pages
    // of one person cannot both get the last one. Returns why the person doesn't get it today, or null.
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        try
        {
            await using var db = await OpenAsync();
            var used = await db.QueryFirstAsync<int>("""
                INSERT INTO planet_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = planet_used.used + 1 RETURNING used
                """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });

            return Allowance.WhyNot(what, used);
        }
        catch (Exception ex)
        {
            // Without the count there would be no limit, so nothing that costs money is done
            Log.Instance.Warning($"The use of person {Short.Hash(userId)} could not be counted: {ex.GetType().Name}: {ex.Message}");
            return "I cannot keep count right now, so I am not answering. Try again in a moment";
        }
    }

    // Why the person gets no more of it today, or null when some is left. Counts nothing.
    private async Task<string?> WhyNoMoreAsync(string userId, Costly what)
    {
        try
        {
            await using var db = await OpenAsync();
            var used = await db.QueryFirstOrDefaultAsync<int>(
                "SELECT used FROM planet_used WHERE user_id = @userId AND day = @day AND what = @what",
                new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });

            return Allowance.IsUsedUp(what, used) ? Allowance.UsedUpLine(what) : null;
        }
        catch (Exception ex)
        {
            // The same answer as when the use cannot be counted: nothing that costs money is given.
            Log.Instance.Warning($"The use of person {Short.Hash(userId)} could not be read: {ex.GetType().Name}: {ex.Message}");
            return "I cannot keep count right now, so I am not listening. Try again in a moment";
        }
    }

    // The stories come only when they changed since `known`, so a room that is up to date reads one small row.
    private async Task<StoredEdition> ReadEditionAsync(long known)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<StoredEdition>("""
            SELECT version AS Version, CASE WHEN version <> @known THEN stories::text END AS Stories, has_news AS HasNews, written_at AS WrittenAt, refreshed_at AS RefreshedAt
            FROM planet_edition WHERE id = 1
            """, new { known });
    }

    // One room at a time refreshes. Returns the captions kept with the edition when this room got the
    // turn, and null when the edition is fresh or another room is at it.
    private async Task<string?> ClaimRefreshAsync()
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<string>("""
            UPDATE planet_edition SET claimed_until = now() + make_interval(secs => @claim)
            WHERE id = 1 AND refreshed_at <= now() - make_interval(secs => @every) AND (claimed_until IS NULL OR claimed_until < now())
            RETURNING drafts::text
            """, new { claim = EditionRules.ClaimFor.TotalSeconds, every = EditionRules.RefreshEvery.TotalSeconds });
    }

    // An edition that is not complete has only the satellite events. Every room shows it while this room
    // reads the news and finishes the refresh. Returns the new version.
    private async Task<long> SaveEditionAsync(IReadOnlyList<Briefing> stories, bool isComplete)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<long>("""
            UPDATE planet_edition SET version = version + 1, stories = @stories::jsonb, has_news = @isComplete, written_at = now(),
                drafts = CASE WHEN @isComplete THEN @drafts::jsonb ELSE drafts END,
                refreshed_at = CASE WHEN @isComplete THEN now() ELSE refreshed_at END,
                claimed_until = CASE WHEN @isComplete THEN NULL ELSE claimed_until END
            WHERE id = 1 RETURNING version
            """, new { stories = EditionRules.ToJson(stories), drafts = EditionRules.ToJson(_briefingDrafts.Export()), isComplete });
    }

    // What a person used on a day is of no use two days later.
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("DELETE FROM planet_used WHERE day < current_date - 1");

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} counts of use from earlier days");
        }
    }
}
