using Npgsql;

// What the app keeps:
//   cheatcode_world  a person's own cheats, with the words they asked for each. Whose: that person.
//   cheatcode_link   a checked copy of the cheats that were on, as a link opens it: names and code, and no word of its maker. Whose: the maker.
//   cheatcode_use    how much one person had the AIs do on a day. Whose: that person.
//   cheatcode_cleared  when somebody deleted their data or stopped sharing, for a day, so that no instance saves afterwards what was asked for before.
//                    It holds a hash of the user id and a time. It is not declared as personal data, because deleting the account is exactly when the mark is needed.
public partial class CheatcodeApp
{
    // Where the platform keeps per-user values, among them the worlds from before worlds had a table: this table when the app's state is in
    // its database, and files in this folder when it is not
    private const string StateTable = "ikon_reactive_storage";
    private const string StateFolder = "reactive-storage/";

    private sealed class Store(IApp<SessionIdentity, ClientParameters> app) : IStore
    {
        public async Task CreateTablesAsync()
        {
            await using var db = await OpenAsync();
            await db.ExecuteAsync("""
                CREATE TABLE IF NOT EXISTS cheatcode_world (user_id text PRIMARY KEY, cheats jsonb NOT NULL, used_at timestamptz NOT NULL);
                CREATE TABLE IF NOT EXISTS cheatcode_link (key text PRIMARY KEY, user_id text NOT NULL, print text NOT NULL, cheats jsonb NOT NULL, used_at timestamptz NOT NULL, UNIQUE (user_id, print));
                CREATE TABLE IF NOT EXISTS cheatcode_use (user_id text NOT NULL, day date NOT NULL, kind text NOT NULL, count int NOT NULL, PRIMARY KEY (user_id, day, kind));
                CREATE TABLE IF NOT EXISTS cheatcode_cleared (who text PRIMARY KEY, at timestamptz NOT NULL);
                """);
        }

        public async Task<IReadOnlyList<Cheat>?> WorldAsync(string userId, DateTimeOffset at)
        {
            await using var db = await OpenAsync();
            return Read(await db.QueryFirstOrDefaultAsync<string>("UPDATE cheatcode_world SET used_at = @at WHERE user_id = @userId RETURNING cheats::text", new { userId, at }));
        }

        public Task<bool> SaveWorldAsync(string userId, IReadOnlyList<Cheat> cheats, DateTimeOffset begun, DateTimeOffset at) => InTurnAsync(userId, async (db, turn) => await db.ExecuteAsync("""
            INSERT INTO cheatcode_world (user_id, cheats, used_at)
            SELECT @userId, @json::jsonb, @at WHERE NOT EXISTS (SELECT 1 FROM cheatcode_cleared WHERE who = @who AND at >= @begun)
            ON CONFLICT (user_id) DO UPDATE SET cheats = EXCLUDED.cheats, used_at = EXCLUDED.used_at
            """, new { userId, json = JsonSerializer.Serialize(cheats), at, begun, who = Who(Everything, userId) }, turn) > 0);

        public Task ClearAsync(string userId, DateTimeOffset at) => InTurnAsync(userId, async (db, turn) => await db.ExecuteAsync($"""
            {Mark};
            DELETE FROM cheatcode_link WHERE user_id = @userId;
            DELETE FROM cheatcode_world WHERE user_id = @userId
            """, new { userId, at, who = Who(Everything, userId) }, turn));

        public async Task<string?> LinkOfAsync(string userId, string print)
        {
            await using var db = await OpenAsync();
            return await db.QueryFirstOrDefaultAsync<string>("SELECT key FROM cheatcode_link WHERE user_id = @userId AND print = @print", new { userId, print });
        }

        public Task<string?> LinkAsync(string key, string userId, string print, IReadOnlyList<Cheat> shared, DateTimeOffset begun, DateTimeOffset at) => InTurnAsync(userId, (db, turn) => db.QueryFirstOrDefaultAsync<string?>("""
            INSERT INTO cheatcode_link (key, user_id, print, cheats, used_at)
            SELECT @key, @userId, @print, @json::jsonb, @at WHERE NOT EXISTS (SELECT 1 FROM cheatcode_cleared WHERE who IN (@who, @links) AND at >= @begun)
            ON CONFLICT (user_id, print) DO UPDATE SET used_at = EXCLUDED.used_at RETURNING key
            """, new { key, userId, print, json = JsonSerializer.Serialize(shared), at, begun, who = Who(Everything, userId), links = Who(Links, userId) }, turn));

        public async Task<IReadOnlyList<Cheat>?> VisitAsync(string key, DateTimeOffset at)
        {
            await using var db = await OpenAsync();
            return Read(await db.QueryFirstOrDefaultAsync<string>("UPDATE cheatcode_link SET used_at = @at WHERE key = @key RETURNING cheats::text", new { key, at }));
        }

        public async Task<bool> HasLinksAsync(string userId)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM cheatcode_link WHERE user_id = @userId)", new { userId });
        }

        public Task<int> UnlinkAsync(string userId, DateTimeOffset at) => InTurnAsync(userId, async (db, turn) =>
        {
            await db.ExecuteAsync(Mark, new { at, who = Who(Links, userId) }, turn);
            return await db.ExecuteAsync("DELETE FROM cheatcode_link WHERE user_id = @userId", new { userId }, turn);
        });

        public async Task<int> CountAsync(string userId, DateOnly day, Use use)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<int>("""
                INSERT INTO cheatcode_use (user_id, day, kind, count) VALUES (@userId, @day::date, @kind, 1)
                ON CONFLICT (user_id, day, kind) DO UPDATE SET count = cheatcode_use.count + 1 RETURNING count
                """, new { userId, day = Day(day), kind = use.ToString() });
        }

        public async Task<int> CountedAsync(string userId, DateOnly day, Use use)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<int>("SELECT coalesce((SELECT count FROM cheatcode_use WHERE user_id = @userId AND day = @day::date AND kind = @kind), 0)", new { userId, day = Day(day), kind = use.ToString() });
        }

        public async Task<(int Worlds, int Links)> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
        {
            await using var db = await OpenAsync();
            var links = await db.ExecuteAsync("DELETE FROM cheatcode_link WHERE used_at < @since", new { since });
            var worlds = await db.ExecuteAsync("DELETE FROM cheatcode_world WHERE used_at < @since", new { since });
            await db.ExecuteAsync("DELETE FROM cheatcode_use WHERE day < @day::date", new { day = Day(today) });
            await db.ExecuteAsync("DELETE FROM cheatcode_cleared WHERE at < @marksSince", new { marksSince });
            return (worlds, links);
        }

        /// <summary>Deletes the worlds from before worlds had a table, when nothing has written them since <paramref name="since"/>, wherever the platform keeps them.</summary>
        /// <returns>How many.</returns>
        public async Task<int> TakeOldWorldsAsync(DateTimeOffset since)
        {
            var taken = 0;

            // The platform files every person's values of an app under one owner, which it names after the app's class. The app keeps
            // nothing else for one person, so every such file, and every such row below, is an old world
            var owner = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(typeof(CheatcodeApp).FullName ?? nameof(CheatcodeApp))))[..16];
            var left = new List<AssetUri>();

            await foreach (var file in Asset.Instance.EnumerateAsync(new AssetQuery(AssetClass.CloudFilePrivate) { UserId = owner, FolderPrefix = StateFolder }))
            {
                if (Keeper.IsLeft(file.Metadata.LastModified, since))
                {
                    left.Add(file.AssetUri);
                }
            }

            foreach (var file in left)
            {
                await Asset.Instance.DeleteAsync(file, permanently: true);
                taken++;
            }

            await using var db = await OpenAsync();

            try
            {
                return taken + await db.ExecuteAsync($"DELETE FROM {StateTable} WHERE updated_at < @since AND scope_key LIKE '%:user:%'", new { since });
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // The platform keeps these values as files only, which are deleted above
                return taken;
            }
        }

        private const string Everything = "cheatcode-cleared";
        private const string Links = "cheatcode-unlinked";
        private const string Mark = "INSERT INTO cheatcode_cleared (who, at) VALUES (@who, @at) ON CONFLICT (who) DO UPDATE SET at = greatest(cheatcode_cleared.at, excluded.at)";

        // The mark outlives the account for a day, so it holds no user id
        private static string Who(string what, string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{what}:{userId}")));

        /// <summary>One person's saves and deletions take turns in the database, whichever instances they come from: a save either ends before the deletion, which then deletes it, or begins after it and finds its mark.</summary>
        private async Task<T> InTurnAsync<T>(string userId, Func<DbConnection, DbTransaction, Task<T>> work)
        {
            await using var db = await OpenAsync();
            await using var turn = await db.BeginTransactionAsync();
            await db.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@who, 0))", new { who = Who(Everything, userId) }, turn);
            var done = await work(db, turn);
            await turn.CommitAsync();
            return done;
        }

        private static IReadOnlyList<Cheat>? Read(string? json) => json == null ? null : JsonSerializer.Deserialize<List<Cheat>>(json) ?? [];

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
}
