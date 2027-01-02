// What the app keeps:
//   slipstream_driver  what a person is called, and how they want to hear the commentator. Whose: that person's.
//   slipstream_track   a track an AI made, under the id in its link. Whose: the one who wished for it.
//   slipstream_lap     a person's best lap on a track and its path. The best of all is the ghost. Whose: the driver's.
//   slipstream_result  how one person's car did in one race of a room. Somebody with two phones has two cars, so the seat is part of the key. The season table and what the commentator remembers come from these. Whose: the driver's.
//   slipstream_used    how much of what costs money a person has used today. Whose: that person's.
// Laps and results say who drove, and the name comes from slipstream_driver, so that a new name or a deletion counts everywhere.
public partial class SlipstreamApp
{
    private sealed record Habits(string Name, bool IsMuted, string Language);

    private sealed record DriverRow(string Name, bool IsChecked, bool IsMuted, string Language);

    private sealed record TrackRow(string Track, bool IsChecked);

    private sealed record LapRow(string UserId, string Name, bool IsChecked, int Color, int TimeMs, byte[] Path);

    private sealed record ResultRow(Guid RaceId, DateTime At, string TrackId, string UserId, string Name, bool IsChecked, int Seat, int Place, int Points, string Crashes);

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
            CREATE TABLE IF NOT EXISTS slipstream_driver (user_id text PRIMARY KEY, name text NOT NULL, is_muted boolean NOT NULL, language text NOT NULL);
            CREATE TABLE IF NOT EXISTS slipstream_track (id text PRIMARY KEY, track jsonb NOT NULL, at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS slipstream_lap (
                track_id text NOT NULL, user_id text NOT NULL, color integer NOT NULL, time_ms integer NOT NULL,
                path bytea NOT NULL, at timestamptz NOT NULL DEFAULT now(), PRIMARY KEY (track_id, user_id));
            CREATE INDEX IF NOT EXISTS slipstream_lap_best ON slipstream_lap (track_id, time_ms);
            CREATE TABLE IF NOT EXISTS slipstream_result (
                room text NOT NULL, race_id uuid NOT NULL, user_id text NOT NULL, track_id text NOT NULL, place integer NOT NULL,
                points integer NOT NULL, crashes jsonb NOT NULL, at timestamptz NOT NULL);
            CREATE INDEX IF NOT EXISTS slipstream_result_room ON slipstream_result (room, at);
            CREATE TABLE IF NOT EXISTS slipstream_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            ALTER TABLE slipstream_driver ADD COLUMN IF NOT EXISTS is_checked boolean NOT NULL DEFAULT false, ADD COLUMN IF NOT EXISTS seen_at timestamptz NOT NULL DEFAULT now();
            ALTER TABLE slipstream_track ADD COLUMN IF NOT EXISTS user_id text, ADD COLUMN IF NOT EXISTS is_checked boolean NOT NULL DEFAULT false, ADD COLUMN IF NOT EXISTS seen_at timestamptz NOT NULL DEFAULT now();
            ALTER TABLE slipstream_lap DROP COLUMN IF EXISTS name;
            ALTER TABLE slipstream_result DROP COLUMN IF EXISTS name, ADD COLUMN IF NOT EXISTS seat integer NOT NULL DEFAULT 7;
            ALTER TABLE slipstream_result DROP CONSTRAINT IF EXISTS slipstream_result_pkey;
            CREATE UNIQUE INDEX IF NOT EXISTS slipstream_result_car ON slipstream_result (race_id, user_id, seat);
            """);
    }

    private async Task<DriverRow?> FindHabitsAsync(string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<DriverRow>("UPDATE slipstream_driver SET seen_at = now() WHERE user_id = @userId RETURNING name AS Name, is_checked AS IsChecked, is_muted AS IsMuted, language AS Language", new { userId });
    }

    /// <summary>Keeps what is given and leaves the rest as it was.</summary>
    /// <param name="name">Only one that has passed the check.</param>
    private async Task SaveHabitsAsync(string userId, string? name = null, bool? isMuted = null, string? language = null)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO slipstream_driver (user_id, name, is_checked, is_muted, language)
            VALUES (@userId, COALESCE(@name::text, ''), true, COALESCE(@isMuted::boolean, false), COALESCE(@language::text, ''))
            ON CONFLICT (user_id) DO UPDATE SET name = COALESCE(@name::text, slipstream_driver.name), is_checked = slipstream_driver.is_checked OR @name::text IS NOT NULL,
                is_muted = COALESCE(@isMuted::boolean, slipstream_driver.is_muted), language = COALESCE(@language::text, slipstream_driver.language)
            """, new { userId, name, isMuted, language });
    }

    private async Task<Road?> FindRoadAsync(string id)
    {
        if (ReadyTracks.Road(id) is { } ready)
        {
            return ready;
        }

        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<TrackRow>("UPDATE slipstream_track SET seen_at = now() WHERE id = @id RETURNING track::text AS Track, is_checked AS IsChecked", new { id });

        if (row == null)
        {
            return null;
        }

        var track = TrackRules.Check(TrackRules.FromJson(row.Track));

        if (!row.IsChecked)
        {
            (track, var isChecked) = await WithFineNameAsync(track);

            if (isChecked)
            {
                await db.ExecuteAsync("UPDATE slipstream_track SET track = @json::jsonb, is_checked = true WHERE id = @id", new { id, json = TrackRules.ToJson(track) });
            }
        }

        return new Road(track);
    }

    private async Task SaveTrackAsync(Track track, string userId, bool isChecked)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("INSERT INTO slipstream_track (id, track, user_id, is_checked) VALUES (@Id, @json::jsonb, @userId, @isChecked)", new { track.Id, json = TrackRules.ToJson(track), userId, isChecked });
    }

    private async Task<BestLap?> BestLapAsync(string track)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<LapRow>("""
            SELECT l.user_id AS UserId, COALESCE(d.name, '') AS Name, COALESCE(d.is_checked, true) AS IsChecked, color AS Color, time_ms AS TimeMs, path AS Path
            FROM slipstream_lap l LEFT JOIN slipstream_driver d ON d.user_id = l.user_id WHERE track_id = @track ORDER BY time_ms LIMIT 1
            """, new { track });

        if (row is { IsChecked: false, Name.Length: > 0 })
        {
            CheckKeptNameAsync(row.UserId, row.Name).ObserveInBackground();
        }

        return row == null ? null : new BestLap(row.UserId, Words.NameFor(row.Name, row.IsChecked, row.Color), row.Color, row.TimeMs / 1000.0, row.Path);
    }

    private async Task SaveLapAsync(string track, BestLap lap)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO slipstream_lap (track_id, user_id, color, time_ms, path) VALUES (@track, @UserId, @Color, @timeMs, @Path)
            ON CONFLICT (track_id, user_id) DO UPDATE SET color = EXCLUDED.color, time_ms = EXCLUDED.time_ms, path = EXCLUDED.path, at = now()
            WHERE EXCLUDED.time_ms < slipstream_lap.time_ms
            """, new { track, lap.UserId, lap.Color, timeMs = (int)Math.Round(lap.Time * 1000), lap.Path });
    }

    /// <returns>False when the person has chosen another name meanwhile.</returns>
    private async Task<bool> SettleNameAsync(string userId, string name, string fine)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("UPDATE slipstream_driver SET name = @fine, is_checked = true WHERE user_id = @userId AND name = @name AND NOT is_checked", new { userId, name, fine }) > 0;
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        var used = await db.QueryFirstAsync<int>("""
            INSERT INTO slipstream_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = slipstream_used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
        return Allowance.WhyNot(what, used);
    }

    /// <summary>Deletes what is kept about a person, except for what they have used today: deleting it would give them a new day.</summary>
    private async Task DeletePersonAsync(string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            DELETE FROM slipstream_lap WHERE user_id = @userId OR track_id IN (SELECT id FROM slipstream_track WHERE user_id = @userId);
            DELETE FROM slipstream_track WHERE user_id = @userId;
            DELETE FROM slipstream_result WHERE user_id = @userId;
            DELETE FROM slipstream_driver WHERE user_id = @userId;
            """, new { userId });
    }

    /// <summary>Deletes what nobody has used for 90 days. The best lap on a ready track stays, under a number.</summary>
    [Scheduled(Daily = "03:20", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM slipstream_used WHERE day < current_date - 1;
            DELETE FROM slipstream_driver WHERE seen_at < now() - interval '90 days';
            DELETE FROM slipstream_track WHERE seen_at < now() - interval '90 days';
            DELETE FROM slipstream_result WHERE room IN (SELECT room FROM slipstream_result GROUP BY room HAVING max(at) < now() - interval '90 days');
            DELETE FROM slipstream_lap l WHERE NOT EXISTS (SELECT 1 FROM slipstream_track t WHERE t.id = l.track_id) AND l.track_id <> ALL(@ready)
                OR l.at < now() - interval '90 days' AND NOT EXISTS (SELECT 1 FROM slipstream_driver d WHERE d.user_id = l.user_id)
                AND EXISTS (SELECT 1 FROM slipstream_lap faster WHERE faster.track_id = l.track_id AND faster.time_ms < l.time_ms);
            """, new { ready = ReadyTracks.All.Select(t => t.Id).ToArray() });

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} rows that nobody has used for long");
        }
    }

    private async Task<Season> SeasonAsync()
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<ResultRow>("""
            SELECT race_id AS RaceId, at AS At, track_id AS TrackId, r.user_id AS UserId, COALESCE(d.name, '') AS Name, COALESCE(d.is_checked, true) AS IsChecked,
                seat AS Seat, place AS Place, points AS Points, crashes::text AS Crashes
            FROM slipstream_result r LEFT JOIN slipstream_driver d ON d.user_id = r.user_id WHERE room = @Room ORDER BY at DESC LIMIT 2000
            """, new { app.SessionIdentity.Room });
        return new Season([.. rows.Select(r => new PastResult(r.RaceId, r.At, r.TrackId, r.UserId, Words.NameFor(r.Name, r.IsChecked, r.Seat), r.Seat, r.Place, r.Points, JsonSerializer.Deserialize<Dictionary<int, int>>(r.Crashes) ?? []))]);
    }

    private async Task SaveResultAsync(PastResult result)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO slipstream_result (room, race_id, user_id, seat, track_id, place, points, crashes, at)
            VALUES (@Room, @RaceId, @UserId, @Seat, @TrackId, @Place, @Points, @crashes::jsonb, @At) ON CONFLICT (race_id, user_id, seat) DO NOTHING
            """, new { app.SessionIdentity.Room, result.RaceId, result.UserId, result.Seat, result.TrackId, result.Place, result.Points, crashes = JsonSerializer.Serialize(result.Crashes), result.At });
    }
}
