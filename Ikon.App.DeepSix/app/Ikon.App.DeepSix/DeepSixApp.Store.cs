// What the app keeps:
//   deepsix_mission    a mission that an AI designed from somebody's wish and the rules then built. The wish itself is not kept. Whose: that person's.
//   deepsix_log        the log of a dive that people took part in. It holds no names and no ids. Whose: its crew's, through deepsix_log_crew.
//   deepsix_log_crew   who stood at a station in a logged dive. Whose: that person's. A log without anybody left is deleted.
//   deepsix_used       how much a person has used today of what costs money. Whose: that person's.
//   deepsix_forgotten  when somebody last deleted their data, under a hash of their id, for a day. Every instance checks it in the statement that saves a mission or a log,
//                      so nothing that began before a deletion is written after it, also by an instance that never heard of the deletion. Whose: nobody's; it holds no id.
public partial class DeepSixApp
{
    // When the database is slow, a page waits at most this long and then opens without what is saved
    private static readonly TimeSpan LongestRead = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(3);
    private const int SaveAttempts = 3;

    private readonly Keeping _keeping = new();

    private sealed record MissionRow(string Id, string Mission);

    /// <summary>A mission in somebody's list.</summary>
    private sealed record MissionCard(string Id, string Name, string Brief);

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
                await CreateTablesAsync();
                return;
            }
            catch (Exception e) when (attempt < 6)
            {
                // Until the tables are there, every read and count fails, and each caller goes on without it
                Log.Instance.Warning($"Attempt {attempt} to prepare the tables in {Place} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 5), app.StoppingToken);
            }
        }
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS deepsix_mission (id text PRIMARY KEY, user_id text NOT NULL, mission jsonb NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
            CREATE INDEX IF NOT EXISTS deepsix_mission_user ON deepsix_mission (user_id);
            CREATE TABLE IF NOT EXISTS deepsix_log (id text PRIMARY KEY, log jsonb NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS deepsix_log_crew (log_id text NOT NULL, user_id text NOT NULL, PRIMARY KEY (log_id, user_id));
            CREATE TABLE IF NOT EXISTS deepsix_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            CREATE TABLE IF NOT EXISTS deepsix_forgotten (mark text PRIMARY KEY, at timestamptz NOT NULL);
            """);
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
            // When the count can't be saved, the paid service isn't used. The levers and the ready lines go on
            Log.Instance.Error($"A {what} of user {userId} could not be counted, so they don't get it: {e.GetType().Name}");
            return DailyLimit.WhyNotCounted(what);
        }
    }

    private async Task<int> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<int>("""
            INSERT INTO deepsix_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = deepsix_used.used + 1 RETURNING used
            """, new { userId, day = Today, what = what.ToString() });
    }

    /// <summary>Saves the log of a dive that people took part in, and gives it a link.</summary>
    private async Task KeepLogAsync(Boat boat)
    {
        var (number, log, crew, since) = (boat.Number, boat.Log, boat.Crew.ToList(), boat.OpenedAt);

        if (log == null || crew.Count == 0)
        {
            return;
        }

        var id = NewId();

        for (var attempt = 1; attempt <= SaveAttempts; attempt++)
        {
            try
            {
                if (!await SaveLogAsync(id, log, crew, since))
                {
                    return;
                }

                if (boat.Number == number)
                {
                    boat.LogId = id;
                    Show(boat);
                }

                return;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to save log {Short(id)} failed: {e.GetType().Name}");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2));
            }
        }

        Log.Instance.Error($"Log {Short(id)} of a dive with {crew.Count} people was not saved after {SaveAttempts} attempts");

        if (boat.Number == number)
        {
            boat.IsLogLost = true;
            Show(boat);
        }
    }

    // Taken for a person in the transaction that writes something of theirs, and in the one that deletes their data, so the two never run at the same time
    private const string LockPerson = "SELECT pg_advisory_xact_lock(hashtextextended(@mark, 0))";

    // True when the person has deleted their data at or after the moment that what is written now began
    private const string HasForgottenSince = "EXISTS (SELECT 1 FROM deepsix_forgotten f WHERE f.mark = @mark AND f.at >= @since)";

    /// <summary>The log and its crew are saved together or not at all, so a log is never there without anybody it belongs to.</summary>
    /// <returns>False when everybody on board has deleted their data since the dive began, so that nothing is kept.</returns>
    private async Task<bool> SaveLogAsync(string id, DiveLog log, IReadOnlyList<string> crew, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        await db.ExecuteAsync("INSERT INTO deepsix_log (id, log) VALUES (@id, @log::jsonb) ON CONFLICT (id) DO NOTHING", new { id, log = JsonSerializer.Serialize(log, Stored.Json) }, saving);
        var kept = 0;

        // Always in the same order, so that two logs with the same people never wait for each other
        foreach (var userId in crew.Order(StringComparer.Ordinal))
        {
            // Nothing is written about somebody who has deleted their data since the dive began, here or in another instance
            var written = await _keeping.KeepAsync(userId, since, async () =>
            {
                var mark = Stored.Mark(userId);
                await db.ExecuteAsync(LockPerson, new { mark }, saving);
                var rows = await db.ExecuteAsync($"INSERT INTO deepsix_log_crew (log_id, user_id) SELECT @id, @userId WHERE NOT {HasForgottenSince} ON CONFLICT DO NOTHING", new { id, userId, mark, since }, saving);
                return rows > 0 ? userId : null;
            });
            kept += written == null ? 0 : 1;
        }

        if (kept == 0)
        {
            await saving.RollbackAsync();
            return false;
        }

        await saving.CommitAsync();
        return true;
    }

    private async Task<DiveLog?> ReadLogAsync(string id)
    {
        await using var db = await OpenAsync();
        var json = await db.QueryFirstOrDefaultAsync<string>("UPDATE deepsix_log SET seen_at = now() WHERE id = @id RETURNING log::text", new { id });
        return json == null ? null : JsonSerializer.Deserialize<DiveLog>(json, Stored.Json);
    }

    /// <param name="since">When the person asked for it.</param>
    /// <returns>False when the person has deleted their data since they asked, so that nothing is kept.</returns>
    private async Task<bool> SaveMissionAsync(string userId, Mission mission, DateTimeOffset since)
    {
        await using var db = await OpenAsync();
        await using var saving = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, saving);
        var rows = await db.ExecuteAsync($"INSERT INTO deepsix_mission (id, user_id, mission) SELECT @Id, @userId, @json::jsonb WHERE NOT {HasForgottenSince}",
            new { mission.Id, userId, json = JsonSerializer.Serialize(mission, Stored.Json), mark, since }, saving);
        await saving.CommitAsync();
        return rows > 0;
    }

    /// <summary>A mission as it is stored, brought within the limits again, because nothing that is read is trusted.</summary>
    private static Mission? ReadMission(MissionRow row)
    {
        try
        {
            return JsonSerializer.Deserialize<Mission>(row.Mission, Stored.Json) is { Legs: not null, Hazards: not null, Things: not null } mission ? MissionRules.Check(mission with { Id = row.Id }) : null;
        }
        catch (JsonException)
        {
            // A row from an older version of the app is no mission any more
            return null;
        }
    }

    private async Task<Mission?> ReadMissionAsync(string id)
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<MissionRow>("UPDATE deepsix_mission SET seen_at = now() WHERE id = @id RETURNING id AS Id, mission::text AS Mission", new { id });
        return row == null ? null : ReadMission(row);
    }

    private async Task<IReadOnlyList<Mission>> ReadMissionsAsync(string userId)
    {
        await using var db = await OpenAsync();
        var rows = await db.QueryAsync<MissionRow>("SELECT id AS Id, mission::text AS Mission FROM deepsix_mission WHERE user_id = @userId ORDER BY seen_at DESC LIMIT 12", new { userId });
        return [.. rows.Select(ReadMission).OfType<Mission>()];
    }

    /// <summary>
    /// "Delete my data". Only today's count stays, or deleting would lift the limit. A log goes when nobody of its crew is left: only the logs that this person
    /// was on are looked at, so a log that another crew is saving at this moment is never taken for one without a crew.
    /// </summary>
    /// <param name="at">When the person asked for it. Nothing of theirs that began before is written after this, by any instance.</param>
    private async Task DeletePersonAsync(string userId, DateTimeOffset at)
    {
        await using var db = await OpenAsync();
        await using var deleting = await db.BeginTransactionAsync();
        var mark = Stored.Mark(userId);
        await db.ExecuteAsync(LockPerson, new { mark }, deleting);
        await db.ExecuteAsync("""
            INSERT INTO deepsix_forgotten (mark, at) VALUES (@mark, @at) ON CONFLICT (mark) DO UPDATE SET at = GREATEST(deepsix_forgotten.at, EXCLUDED.at);
            DELETE FROM deepsix_mission WHERE user_id = @userId;
            WITH mine AS (DELETE FROM deepsix_log_crew WHERE user_id = @userId RETURNING log_id)
            DELETE FROM deepsix_log l USING mine WHERE l.id = mine.log_id AND NOT EXISTS (SELECT 1 FROM deepsix_log_crew c WHERE c.log_id = l.id AND c.user_id <> @userId);
            """, new { userId, mark, at }, deleting);
        await deleting.CommitAsync();
    }

    /// <summary>Deletes what nobody has used for 90 days, the counts of past days, the marks of deletions that no dive or wish can be older than, and logs whose crew is gone.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM deepsix_used WHERE day < current_date - 1;
            DELETE FROM deepsix_forgotten WHERE at < now() - interval '1 day';
            DELETE FROM deepsix_mission WHERE seen_at < now() - interval '90 days';
            DELETE FROM deepsix_log WHERE seen_at < now() - interval '90 days';
            DELETE FROM deepsix_log_crew c WHERE NOT EXISTS (SELECT 1 FROM deepsix_log l WHERE l.id = c.log_id);
            DELETE FROM deepsix_log l WHERE NOT EXISTS (SELECT 1 FROM deepsix_log_crew c WHERE c.log_id = l.id) AND l.seen_at < now() - interval '1 hour';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} old rows");
        }
    }
}
