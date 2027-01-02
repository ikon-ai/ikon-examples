using Npgsql;

// What the app keeps:
//   limelight_person     the name somebody last played under, kept after it was checked, to fill it in next time. Whose: that person's.
//   limelight_used       how much of what costs money a person has used on a day. Whose: that person's.
//   limelight_forgotten  when somebody deleted their data, for a day, so that no room keeps a name it was checking then or a contestant whose
//                        deletion it did not hear of. It holds a hash of the user id and a time. It is not declared as personal data, because
//                        deleting the account is exactly when the mark is needed.
// A show is kept nowhere: it lives in the memory of its room and ends with it.
public partial class LimelightApp
{
    // Where the platform keeps the values that a room saved for one person, which were the names before they were checked and got a table
    private const string StateTable = "ikon_reactive_storage";

    private sealed class Store(IApp<SessionIdentity, ClientParameters> app) : IStore
    {
        public Task CreateTablesAsync() => RunAsync("""
            CREATE TABLE IF NOT EXISTS limelight_person (user_id text PRIMARY KEY, name text NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS limelight_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            CREATE TABLE IF NOT EXISTS limelight_forgotten (who text PRIMARY KEY, at timestamptz NOT NULL);
            """, new { });

        public async Task<string?> UseNameAsync(string userId, DateTimeOffset at)
        {
            await using var db = await OpenAsync();
            return await db.QueryFirstOrDefaultAsync<string>("UPDATE limelight_person SET seen_at = @at WHERE user_id = @userId RETURNING name", new { userId, at });
        }

        public Task KeepNameAsync(string userId, string name, DateTimeOffset begun, DateTimeOffset at) => RunAsync("""
            INSERT INTO limelight_person (user_id, name, seen_at)
            SELECT @userId, @name, @at WHERE NOT EXISTS (SELECT 1 FROM limelight_forgotten WHERE who = @who AND at >= @begun)
            ON CONFLICT (user_id) DO UPDATE SET name = excluded.name, seen_at = excluded.seen_at
            """, new { userId, name, at, who = Who(userId), begun });

        public async Task ClearAsync(string userId)
        {
            await RunAsync("DELETE FROM limelight_person WHERE user_id = @userId", new { userId });

            // The names from before they had a table, which each room kept for itself. The platform's own values for the person stay
            await RunUnlessMissingAsync($@"DELETE FROM {StateTable} WHERE scope_key LIKE @theirs ESCAPE '\' AND stable_id NOT LIKE 'ikon.platform.%'",
                new { theirs = $"%:user:{userId.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}" });
        }

        public Task MarkForgottenAsync(string userId, DateTimeOffset at) => RunAsync("""
            INSERT INTO limelight_forgotten (who, at) VALUES (@who, @at) ON CONFLICT (who) DO UPDATE SET at = greatest(limelight_forgotten.at, excluded.at)
            """, new { who = Who(userId), at });

        public async Task<DateTimeOffset?> ForgottenAtAsync(string userId)
        {
            await using var db = await OpenAsync();
            var seconds = await db.ExecuteScalarAsync<double?>("SELECT extract(epoch FROM at)::float8 FROM limelight_forgotten WHERE who = @who", new { who = Who(userId) });

            // Rounded up, so that what was begun in the same millisecond as the deletion is not kept
            return seconds is { } s ? DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Ceiling(s * 1000)) : null;
        }

        public async Task<int> CountAsync(string userId, DateOnly day, Costly what)
        {
            await using var db = await OpenAsync();

            // One statement, so that two pages of one person can't both get the last one
            return await db.QueryFirstAsync<int>("""
                INSERT INTO limelight_used (user_id, day, what, used) VALUES (@userId, @day::date, @what, 1)
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = limelight_used.used + 1 RETURNING used
                """, new { userId, day = Day(day), what = what.ToString() });
        }

        public async Task<int> CountedAsync(string userId, DateOnly day, Costly what)
        {
            await using var db = await OpenAsync();
            return await db.QueryFirstOrDefaultAsync<int>("SELECT used FROM limelight_used WHERE user_id = @userId AND day = @day::date AND what = @what", new { userId, day = Day(day), what = what.ToString() });
        }

        public async Task<int> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
        {
            await using var db = await OpenAsync();
            var names = await db.ExecuteAsync("DELETE FROM limelight_person WHERE seen_at < @since", new { since });
            await db.ExecuteAsync("""
                DELETE FROM limelight_used WHERE day < @day::date;
                DELETE FROM limelight_forgotten WHERE at < @marksSince;
                """, new { day = Day(today), marksSince });

            // A name of the old way that nothing has written since
            return names + await RunUnlessMissingAsync($"DELETE FROM {StateTable} WHERE updated_at < @since AND scope_key LIKE '%:user:%' AND stable_id NOT LIKE 'ikon.platform.%'", new { since });
        }

        // The mark outlives the account for a day, so it holds no user id
        private static string Who(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"limelight-forgotten:{userId}")));

        private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private async Task<DbConnection> OpenAsync()
        {
            var connection = await app.DatabaseAsync();
            await connection.OpenAsync();
            return connection;
        }

        private async Task RunAsync(string sql, object values)
        {
            await using var db = await OpenAsync();
            await db.ExecuteAsync(sql, values);
        }

        /// <returns>How many rows it deleted, or 0 when the platform never made the table because nothing was saved there.</returns>
        private async Task<int> RunUnlessMissingAsync(string sql, object values)
        {
            await using var db = await OpenAsync();

            try
            {
                return await db.ExecuteAsync(sql, values);
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // Nothing was ever saved there, so there is nothing to delete
                return 0;
            }
        }
    }

    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId);

    // "Delete my data" on the first page and the deletion of an account run in an instance that has no show, and a person can be in several rooms
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly Keeper _keeper = new(new Store(app), TimeProvider.System);

    /// <summary>When somebody's data was deleted, as this room saw it, so that a name which was being checked at that moment isn't used afterwards.</summary>
    private readonly ConcurrentDictionary<string, long> _forgotten = new();

    /// <summary>When each contestant began to join this room. A message about a deletion can be lost, and then the mark of the deletion is compared with this.</summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _since = new();

    private bool WasForgottenSince(string userId, long began) => _forgotten.TryGetValue(userId, out var at) && at >= began;

    /// <summary>Takes the person out of the show of this room with what they wrote.</summary>
    private void ForgetHere(string userId)
    {
        _forgotten[userId] = Stopwatch.GetTimestamp();
        _since.TryRemove(userId, out _);
        Change(show => Rules.Leave(show, userId));
    }

    /// <summary>Deletes the kept name, and takes the person out of every running show with what they wrote. What they have used today stays: deleting it would give them a new day.</summary>
    private async Task ForgetEverywhereAsync(string userId)
    {
        ForgetHere(userId);

        try
        {
            // The mark first and the name after it, so that a room which keeps the name at this moment sees one or loses the other
            await _keeper.ForgetAsync(userId);
        }
        finally
        {
            // The rooms are told also when the name could not be deleted
            await SomebodyForgotten.PublishAsync(new Forgotten(userId));
        }
    }

    /// <summary>A message about a deletion may have been lost, so this reads the marks of the people who play here.</summary>
    private async Task ForgetMissedAsync()
    {
        foreach (var (userId, since) in _since.ToList())
        {
            if (await _keeper.WasForgottenSinceAsync(userId, since))
            {
                ForgetHere(userId);
            }
        }
    }

    private async Task ForgetMeAsync()
    {
        await ForgetEverywhereAsync(ReactiveScope.UserId);
        _nameDraft.Value = "";
        _answerDraft.Value = "";
        _joiningHere.Value = false;
        _problem.Value = null;
        _deleted.Value = true;
    }

    /// <summary>The platform deletes the account's rows of the two tables itself. This does the rest of "Delete my data": the mark, the names of the old way, and the shows that are running.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => ForgetEverywhereAsync(args.UserId);

    /// <summary>Deletes the names of people who have not come for 90 days, the counts of days that are over, and the marks of deletions older than a day.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        var names = await _keeper.ForgetUnusedAsync();

        if (names > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted the names of {names} people who have not come for {Keeper.Lifetime.Days} days");
        }
    }
}
