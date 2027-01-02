/// <summary>The best ride of one person on one mountain.</summary>
public sealed record Best(string UserId, string Name, int Color, double Time);

// What the app keeps:
//   powder_mountain  a mountain an AI made, under the id in its link. Whose: the one who wished for it.
//   powder_ride      a person's best ride on a mountain and its path, which others race as a ghost. Whose: the rider's.
//   powder_rider     what a person is called. Rides say who rode, and the name comes from here, so that a new name or a deletion counts everywhere. Whose: that person's.
//   powder_used      how much of what costs money a person has used today. Whose: that person's.
public partial class PowderApp
{
    private const int BestsShown = 5;
    private const int GhostsRaced = 3;

    private sealed record NameRow(string Name, bool IsChecked);

    private sealed record MountainRow(string Mountain, bool IsChecked);

    private sealed record BestRow(string UserId, string Name, bool IsChecked, int Color, int TimeMs);

    private sealed record GhostRow(string UserId, string Name, bool IsChecked, int Color, int TimeMs, byte[] Path);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS powder_mountain (id text PRIMARY KEY, mountain jsonb NOT NULL, at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS powder_ride (
                mountain_id text NOT NULL, user_id text NOT NULL, color integer NOT NULL, time_ms integer NOT NULL,
                path bytea NOT NULL, at timestamptz NOT NULL DEFAULT now(), PRIMARY KEY (mountain_id, user_id));
            CREATE INDEX IF NOT EXISTS powder_ride_best ON powder_ride (mountain_id, time_ms);
            CREATE TABLE IF NOT EXISTS powder_rider (user_id text PRIMARY KEY, name text NOT NULL, is_checked boolean NOT NULL DEFAULT false, seen_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS powder_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            ALTER TABLE powder_mountain ADD COLUMN IF NOT EXISTS user_id text, ADD COLUMN IF NOT EXISTS is_checked boolean NOT NULL DEFAULT false, ADD COLUMN IF NOT EXISTS seen_at timestamptz NOT NULL DEFAULT now();
            ALTER TABLE powder_ride DROP COLUMN IF EXISTS name;
            """);
    }

    private async Task<Mountain?> FindMountainAsync(string id)
    {
        if (ReadyMountains.Find(id) is { } ready)
        {
            return ready;
        }

        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<MountainRow>("UPDATE powder_mountain SET seen_at = now() WHERE id = @id RETURNING mountain::text AS Mountain, is_checked AS IsChecked", new { id });

        if (row == null)
        {
            return null;
        }

        var mountain = MountainRules.Check(MountainRules.FromJson(row.Mountain));

        if (!row.IsChecked)
        {
            (mountain, var isChecked) = await WithFineNameAsync(mountain);

            if (isChecked)
            {
                await db.ExecuteAsync("UPDATE powder_mountain SET mountain = @json::jsonb, is_checked = true WHERE id = @id", new { id, json = MountainRules.ToJson(mountain) });
            }
        }

        return mountain;
    }

    private async Task KeepMountainAsync(Mountain mountain, string userId, bool isChecked)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("INSERT INTO powder_mountain (id, mountain, user_id, is_checked) VALUES (@Id, @json::jsonb, @userId, @isChecked)", new { mountain.Id, json = MountainRules.ToJson(mountain), userId, isChecked });
    }

    private async Task<IReadOnlyList<Best>> BestsAsync(string mountain)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<BestRow>("""
            SELECT b.user_id AS UserId, COALESCE(r.name, '') AS Name, COALESCE(r.is_checked, true) AS IsChecked, color AS Color, time_ms AS TimeMs
            FROM powder_ride b LEFT JOIN powder_rider r ON r.user_id = b.user_id WHERE mountain_id = @mountain ORDER BY time_ms LIMIT @BestsShown
            """, new { mountain, BestsShown });

        foreach (var row in rows)
        {
            CheckKeptName(row.UserId, row.Name, row.IsChecked);
        }

        return [.. rows.Select(r => new Best(r.UserId, Words.NameFor(r.Name, r.IsChecked, r.Color), r.Color, r.TimeMs / 1000.0))];
    }

    /// <summary>The best rides on a mountain, and the person's own.</summary>
    private async Task<IReadOnlyList<SlopeGhost>> GhostsAsync(string mountain, string userId)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<GhostRow>("""
            SELECT ranked.user_id AS UserId, COALESCE(r.name, '') AS Name, COALESCE(r.is_checked, true) AS IsChecked, color AS Color, time_ms AS TimeMs, path AS Path FROM (
                SELECT *, row_number() OVER (ORDER BY time_ms) AS place FROM powder_ride WHERE mountain_id = @mountain) ranked
            LEFT JOIN powder_rider r ON r.user_id = ranked.user_id
            WHERE place <= @GhostsRaced OR ranked.user_id = @userId ORDER BY time_ms
            """, new { mountain, userId, GhostsRaced });
        return [.. rows.Select((r, i) => new SlopeGhost { Mountain = mountain, Index = i, Name = Words.NameFor(r.Name, r.IsChecked, r.Color), Color = r.Color, Time = r.TimeMs / 1000f, IsMine = r.UserId == userId, Path = r.Path })];
    }

    /// <summary>Keeps a ride if it is the person's best on the mountain.</summary>
    private async Task<bool> KeepRideAsync(string mountain, Rider rider, double time, byte[] path)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("""
            INSERT INTO powder_ride (mountain_id, user_id, color, time_ms, path) VALUES (@mountain, @UserId, @Color, @timeMs, @path)
            ON CONFLICT (mountain_id, user_id) DO UPDATE SET color = EXCLUDED.color, time_ms = EXCLUDED.time_ms, path = EXCLUDED.path, at = now()
            WHERE EXCLUDED.time_ms < powder_ride.time_ms
            """, new { mountain, rider.UserId, rider.Color, timeMs = (int)Math.Round(time * 1000), path }) > 0;
    }

    private async Task<NameRow?> FindNameAsync(string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<NameRow>("UPDATE powder_rider SET seen_at = now() WHERE user_id = @userId RETURNING name AS Name, is_checked AS IsChecked", new { userId });
    }

    /// <param name="name">Only one that has passed the check.</param>
    private async Task SaveNameAsync(string userId, string name)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("INSERT INTO powder_rider (user_id, name, is_checked) VALUES (@userId, @name, true) ON CONFLICT (user_id) DO UPDATE SET name = EXCLUDED.name, is_checked = true", new { userId, name });
    }

    /// <returns>False when the person has chosen another name meanwhile.</returns>
    private async Task<bool> SettleNameAsync(string userId, string name, string fine)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("UPDATE powder_rider SET name = @fine, is_checked = true WHERE user_id = @userId AND name = @name AND NOT is_checked", new { userId, name, fine }) > 0;
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        var used = await db.QueryFirstAsync<int>("""
            INSERT INTO powder_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = powder_used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
        return Allowance.WhyNot(what, used);
    }

    /// <summary>Deletes what is kept about a person, except for what they have used today: deleting it would give them a new day.</summary>
    private async Task DeletePersonAsync(string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            DELETE FROM powder_ride WHERE user_id = @userId OR mountain_id IN (SELECT id FROM powder_mountain WHERE user_id = @userId);
            DELETE FROM powder_mountain WHERE user_id = @userId;
            DELETE FROM powder_rider WHERE user_id = @userId;
            """, new { userId });
    }

    /// <summary>Deletes what nobody has used for 90 days. The best times on the ready mountains stay, under a number.</summary>
    [Scheduled(Daily = "03:25", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM powder_used WHERE day < current_date - 1;
            DELETE FROM powder_rider WHERE seen_at < now() - interval '90 days';
            DELETE FROM powder_mountain WHERE seen_at < now() - interval '90 days';
            DELETE FROM powder_ride b WHERE NOT EXISTS (SELECT 1 FROM powder_mountain m WHERE m.id = b.mountain_id) AND b.mountain_id <> ALL(@ready)
                OR b.at < now() - interval '90 days' AND NOT EXISTS (SELECT 1 FROM powder_rider r WHERE r.user_id = b.user_id)
                AND (SELECT count(*) FROM powder_ride faster WHERE faster.mountain_id = b.mountain_id AND faster.time_ms < b.time_ms) >= @BestsShown;
            """, new { BestsShown, ready = ReadyMountains.All.Select(m => m.Id).ToArray() });

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} rows that nobody has used for long");
        }
    }
}
