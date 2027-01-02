using Npgsql;

// What the app keeps:
//   viaduct_kept     a person's line: its bends and what they changed about the world. Whose: that person.
//   viaduct_used     how many times a person asked the engineer on a day. Whose: that person.
//   viaduct_cleared  when somebody deleted their data, for a day, so that no instance keeps what its engineer was working on then. It holds a hash
//                    of the user id and a time. It is not declared as personal data, because deleting the account is exactly when the mark is needed.
public partial class ViaductApp
{
    // Where the platform keeps per-user values when it keeps them in the database (Ikon.App's StorageStatePersistence): one row for each
    // value, with the scope key "<app hash>:<hash of the session identity>:user:<user id>". The app hash is the first 16 hex digits of
    // the SHA-256 of the app class's full name. When the platform keeps them as files instead, each is in its user's own part of the
    // app's files, which can be listed only with that user's id. The app does not know the ids of people who never came back, so it
    // can't reach those files, and the platform deletes them with the account
    private const string StateTable = "ikon_reactive_storage";
    private static readonly string StateScope = $"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(typeof(ViaductApp).FullName ?? nameof(ViaductApp))))[..16]}:%:user:%";

    private sealed class Store(IApp<SessionIdentity, ClientParameters> app) : IStore
    {
        public Task CreateTablesAsync() => RunAsync("""
            CREATE TABLE IF NOT EXISTS viaduct_kept (user_id text PRIMARY KEY, kept jsonb NOT NULL, used_at timestamptz NOT NULL);
            CREATE TABLE IF NOT EXISTS viaduct_used (user_id text NOT NULL, day date NOT NULL, count int NOT NULL, PRIMARY KEY (user_id, day));
            CREATE TABLE IF NOT EXISTS viaduct_cleared (who text PRIMARY KEY, at timestamptz NOT NULL);
            """, new { });

        public async Task<Plan?> KeptAsync(string userId)
        {
            await using var db = await OpenAsync();
            var row = await db.QueryFirstOrDefaultAsync<string>("SELECT kept::text FROM viaduct_kept WHERE user_id = @userId", new { userId });
            return row == null ? null : JsonSerializer.Deserialize<Plan>(row);
        }

        public Task KeepAsync(string userId, Plan plan, DateTimeOffset at) => RunAsync("""
            INSERT INTO viaduct_kept (user_id, kept, used_at) VALUES (@userId, @json::jsonb, @at)
            ON CONFLICT (user_id) DO UPDATE SET kept = EXCLUDED.kept, used_at = EXCLUDED.used_at
            """, new { userId, json = JsonSerializer.Serialize(plan), at });

        public Task UseAsync(string userId, DateTimeOffset at) => RunAsync("UPDATE viaduct_kept SET used_at = @at WHERE user_id = @userId", new { userId, at });

        public Task ClearAsync(string userId) => RunAsync("DELETE FROM viaduct_kept WHERE user_id = @userId", new { userId });

        public Task MarkClearedAsync(string userId, DateTimeOffset at) => RunAsync("""
            INSERT INTO viaduct_cleared (who, at) VALUES (@who, @at) ON CONFLICT (who) DO UPDATE SET at = greatest(viaduct_cleared.at, excluded.at)
            """, new { who = Who(userId), at });

        public async Task<DateTimeOffset?> ClearedAtAsync(string userId)
        {
            await using var db = await OpenAsync();
            var seconds = await db.ExecuteScalarAsync<double?>("SELECT extract(epoch FROM at)::float8 FROM viaduct_cleared WHERE who = @who", new { who = Who(userId) });

            // Rounded up, so that what was begun in the same millisecond as the deletion is not kept
            return seconds is { } s ? DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Ceiling(s * 1000)) : null;
        }

        public async Task<int> CountAsync(string userId, DateOnly day)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<int>("""
                INSERT INTO viaduct_used (user_id, day, count) VALUES (@userId, @day::date, 1)
                ON CONFLICT (user_id, day) DO UPDATE SET count = viaduct_used.count + 1 RETURNING count
                """, new { userId, day = Day(day) });
        }

        public async Task<int> CountedAsync(string userId, DateOnly day)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<int>("SELECT coalesce((SELECT count FROM viaduct_used WHERE user_id = @userId AND day = @day::date), 0)", new { userId, day = Day(day) });
        }

        public async Task<int> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
        {
            await using var db = await OpenAsync();
            var kept = await db.ExecuteAsync("DELETE FROM viaduct_kept WHERE used_at < @since", new { since });
            await db.ExecuteAsync("DELETE FROM viaduct_used WHERE day < @day::date", new { day = Day(today) });
            await db.ExecuteAsync("DELETE FROM viaduct_cleared WHERE at < @marksSince", new { marksSince });
            return kept;
        }

        /// <summary>Deletes the lines from before they had a table, when nothing has written them since <paramref name="since"/>.</summary>
        /// <returns>How many.</returns>
        public async Task<int> TakeOldLinesAsync(DateTimeOffset since)
        {
            await using var db = await OpenAsync();

            try
            {
                // The app keeps nothing else for one person there, so every such row is an old one
                return await db.ExecuteAsync($"DELETE FROM {StateTable} WHERE updated_at < @since AND scope_key LIKE @scope", new { since, scope = StateScope });
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // The platform keeps these values as files, which the app can't list for people who never came back
                return 0;
            }
        }

        // The mark outlives the account for a day, so it holds no user id
        private static string Who(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"viaduct-cleared:{userId}")));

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
    }

    /// <summary>"Delete my data": the line of the person who presses. Only today's count of requests stays, or deleting would lift the limit.</summary>
    private async Task ForgetMeAsync()
    {
        await _keeping.WaitAsync();

        try
        {
            // The engineer stops, and the line they were on is not kept: they began before the deletion
            if (_working is { } working)
            {
                await working.CancelAsync();
            }

            await _keeper.ForgetAsync(UserId);
            _plan.SetFor(UserId, Plan.First);
            _mine.Value = Plan.First;
            _before.Clear();
        }
        finally
        {
            _keeping.Release();
        }

        _chosen.Value = null;
        _said.Value = "Your line is deleted.";

        if (_work.Value == null)
        {
            Show(new Viaduct(_site, Plan.First));
        }
    }

    /// <summary>
    /// Runs when an account is deleted, in an instance that is nobody's. The platform deletes the account's rows itself. This leaves the mark that
    /// keeps the person's own instance from saving a line that its engineer is still working on.
    /// </summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => _keeper.ForgetAsync(args.UserId);

    /// <summary>Deletes the lines of people who didn't come for 90 days.</summary>
    [Scheduled(Daily = "03:55", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        var kept = await _keeper.ForgetUnusedAsync();
        var old = await new Store(app).TakeOldLinesAsync(_keeper.Now - Keeper.Lifetime);

        if (kept > 0 || old > 0)
        {
            Log.Instance.Info($"Deleted the lines of {kept + old} people who didn't come for {Keeper.Lifetime.Days} days");
        }
    }
}
