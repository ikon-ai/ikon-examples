using Npgsql;

// What the app keeps:
//   golem_figure  a figure on somebody's shelf, with what they asked for and the last lines of their talk. Whose: that person.
//   golem_link    a checked copy of a figure, as a link opens it: no words of its maker, no talk. Whose: the maker.
//   golem_use     how much one person had the AIs do on a day. Whose: that person.
//   golem_cleared when somebody deleted their data, for a day, so that no instance keeps a figure that was being modelled then. It holds a hash
//                 of the user id and a time. It is not declared as personal data, because deleting the account is exactly when the mark is needed.
public partial class GolemApp
{
    // Where the platform keeps per-user values, among them the shelves from before figures had a table
    private const string StateTable = "ikon_reactive_storage";

    private sealed class Store(IApp<SessionIdentity, ClientParameters> app) : IStore
    {
        public async Task CreateTablesAsync()
        {
            await using var db = await OpenAsync();
            await db.ExecuteAsync("""
                CREATE TABLE IF NOT EXISTS golem_figure (user_id text NOT NULL, id text NOT NULL, figure jsonb NOT NULL, at timestamptz NOT NULL, used_at timestamptz NOT NULL, PRIMARY KEY (user_id, id));
                CREATE TABLE IF NOT EXISTS golem_link (key text PRIMARY KEY, user_id text NOT NULL, figure_id text NOT NULL, print text NOT NULL, figure jsonb NOT NULL, at timestamptz NOT NULL, used_at timestamptz NOT NULL);
                CREATE INDEX IF NOT EXISTS golem_link_figure ON golem_link (user_id, figure_id);
                CREATE TABLE IF NOT EXISTS golem_use (user_id text NOT NULL, day date NOT NULL, kind text NOT NULL, count int NOT NULL, PRIMARY KEY (user_id, day, kind));
                CREATE TABLE IF NOT EXISTS golem_cleared (who text PRIMARY KEY, at timestamptz NOT NULL);
                """);
        }

        public async Task<IReadOnlyList<Figure>> ShelfAsync(string userId)
        {
            await using var db = await OpenAsync();
            var rows = await db.QueryAsync<string>("SELECT figure::text FROM golem_figure WHERE user_id = @userId ORDER BY at DESC", new { userId });
            return [.. rows.Select(r => JsonSerializer.Deserialize<Figure>(r)).OfType<Figure>()];
        }

        public async Task<Figure?> FigureAsync(string userId, string figureId)
        {
            await using var db = await OpenAsync();
            var row = await db.QueryFirstOrDefaultAsync<string>("SELECT figure::text FROM golem_figure WHERE user_id = @userId AND id = @figureId", new { userId, figureId });
            return row == null ? null : JsonSerializer.Deserialize<Figure>(row);
        }

        public async Task<bool> IsKeptAsync(string userId, string figureId)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM golem_figure WHERE user_id = @userId AND id = @figureId)", new { userId, figureId });
        }

        public async Task<bool> AddAsync(string userId, Figure figure, int most, DateTimeOffset at)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteAsync("""
                INSERT INTO golem_figure (user_id, id, figure, at, used_at) SELECT @userId, @Id, @json::jsonb, @at, @at
                WHERE (SELECT count(*) FROM golem_figure WHERE user_id = @userId) < @most ON CONFLICT (user_id, id) DO NOTHING
                """, new { userId, figure.Id, json = JsonSerializer.Serialize(figure), at, most }) > 0;
        }

        public async Task<bool> ChangeAsync(string userId, Figure figure, DateTimeOffset at)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteAsync("UPDATE golem_figure SET figure = @json::jsonb, used_at = @at WHERE user_id = @userId AND id = @Id", new { userId, figure.Id, json = JsonSerializer.Serialize(figure), at }) > 0;
        }

        public Task RemoveAsync(string userId, string figureId) => RunAsync("""
            DELETE FROM golem_link WHERE user_id = @userId AND figure_id = @figureId;
            DELETE FROM golem_figure WHERE user_id = @userId AND id = @figureId
            """, new { userId, figureId });

        public Task ClearAsync(string userId) => RunAsync("DELETE FROM golem_link WHERE user_id = @userId; DELETE FROM golem_figure WHERE user_id = @userId", new { userId });

        public Task MarkClearedAsync(string userId, DateTimeOffset at) => RunAsync("""
            INSERT INTO golem_cleared (who, at) VALUES (@who, @at) ON CONFLICT (who) DO UPDATE SET at = greatest(golem_cleared.at, excluded.at)
            """, new { who = Who(userId), at });

        public async Task<DateTimeOffset?> ClearedAtAsync(string userId)
        {
            await using var db = await OpenAsync();
            var seconds = await db.ExecuteScalarAsync<double?>("SELECT extract(epoch FROM at)::float8 FROM golem_cleared WHERE who = @who", new { who = Who(userId) });

            // Rounded up, so that a figure asked for in the same millisecond as the deletion is not kept
            return seconds is { } s ? DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Ceiling(s * 1000)) : null;
        }

        public Task UseAsync(string userId, DateTimeOffset at) => RunAsync("UPDATE golem_figure SET used_at = @at WHERE user_id = @userId", new { userId, at });

        public async Task<string?> LinkOfAsync(string userId, string figureId, string print)
        {
            await using var db = await OpenAsync();
            return await db.QueryFirstOrDefaultAsync<string>("SELECT key FROM golem_link WHERE user_id = @userId AND figure_id = @figureId AND print = @print LIMIT 1", new { userId, figureId, print });
        }

        public Task LinkAsync(string key, string userId, string figureId, string print, Figure shared, DateTimeOffset at) => RunAsync("""
            INSERT INTO golem_link (key, user_id, figure_id, print, figure, at, used_at) VALUES (@key, @userId, @figureId, @print, @json::jsonb, @at, @at)
            """, new { key, userId, figureId, print, json = JsonSerializer.Serialize(shared), at });

        public async Task<Linked?> LinkedAsync(string key)
        {
            await using var db = await OpenAsync();
            var row = await db.QueryFirstOrDefaultAsync<LinkRow>("SELECT user_id AS UserId, figure_id AS FigureId, figure::text AS Figure FROM golem_link WHERE key = @key", new { key });
            return row != null && JsonSerializer.Deserialize<Figure>(row.Figure) is { } figure ? new Linked(row.UserId, row.FigureId, figure) : null;
        }

        public Task VisitedAsync(string key, DateTimeOffset at) => RunAsync("UPDATE golem_link SET used_at = @at WHERE key = @key", new { key, at });

        public async Task<bool> HasLinksAsync(string userId, string figureId)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM golem_link WHERE user_id = @userId AND figure_id = @figureId)", new { userId, figureId });
        }

        public Task UnlinkAsync(string userId, string figureId) => RunAsync("DELETE FROM golem_link WHERE user_id = @userId AND figure_id = @figureId", new { userId, figureId });

        public async Task<int> CountAsync(string userId, DateOnly day, Use use)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<int>("""
                INSERT INTO golem_use (user_id, day, kind, count) VALUES (@userId, @day::date, @kind, 1)
                ON CONFLICT (user_id, day, kind) DO UPDATE SET count = golem_use.count + 1 RETURNING count
                """, new { userId, day = Day(day), kind = use.ToString() });
        }

        public async Task<int> CountedAsync(string userId, DateOnly day, Use use)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteScalarAsync<int>("SELECT coalesce((SELECT count FROM golem_use WHERE user_id = @userId AND day = @day::date AND kind = @kind), 0)", new { userId, day = Day(day), kind = use.ToString() });
        }

        public async Task<(int Figures, int Links)> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
        {
            await using var db = await OpenAsync();
            var links = await db.ExecuteAsync("DELETE FROM golem_link WHERE used_at < @since", new { since });
            var figures = await db.ExecuteAsync("DELETE FROM golem_figure WHERE used_at < @since", new { since });
            links += await db.ExecuteAsync("DELETE FROM golem_link l WHERE NOT EXISTS (SELECT 1 FROM golem_figure f WHERE f.user_id = l.user_id AND f.id = l.figure_id)");
            await db.ExecuteAsync("DELETE FROM golem_use WHERE day < @day::date", new { day = Day(today) });
            await db.ExecuteAsync("DELETE FROM golem_cleared WHERE at < @marksSince", new { marksSince });
            return (figures, links);
        }

        /// <summary>Deletes the shelves from before figures had a table, when nothing has written them since <paramref name="since"/>.</summary>
        /// <returns>How many.</returns>
        public async Task<int> TakeOldShelvesAsync(DateTimeOffset since)
        {
            await using var db = await OpenAsync();

            try
            {
                // The app keeps nothing else for one person there, so every such row is an old shelf
                return await db.ExecuteAsync($"DELETE FROM {StateTable} WHERE updated_at < @since AND scope_key LIKE '%:user:%'", new { since });
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // Nothing was ever saved there, so there is nothing to delete
                return 0;
            }
        }

        // The mark outlives the account for a day, so it holds no user id
        private static string Who(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"golem-cleared:{userId}")));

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

        private sealed class LinkRow
        {
            public string UserId { get; set; } = "";

            public string FigureId { get; set; } = "";

            public string Figure { get; set; } = "";
        }
    }
}
