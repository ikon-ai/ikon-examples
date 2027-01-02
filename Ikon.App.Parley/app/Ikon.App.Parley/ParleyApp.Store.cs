using Npgsql;

// What the app keeps:
//   people/<user id>/me.json  a private file with the name, language and voice a person last sat down with. Whose: that person's.
//   parley_used       how much of what costs a person has used on a day. Whose: that person's.
//   parley_forgotten  when somebody deleted their data, for a day, so that no table keeps a name it was checking then or the lines of somebody
//                     whose deletion it did not hear of. It holds a hash of the user id and a time. It is not declared as personal data, because
//                     deleting the account is exactly when the mark is needed.
// The lines of a table are kept nowhere: they live in the memory of its instance and end with it.
public partial class ParleyApp
{
    // Where the platform keeps the values that a table saved for one person, which were names before those got a file, and the values that all
    // tables share for one person, which were the day's counts before those got a table
    private const string StateTable = "ikon_reactive_storage";
    private const string SharedStateTable = "ikon_global_reactive_storage";

    private sealed class Store(IApp<SessionIdentity, ClientParameters> app) : IStore
    {
        public Task CreateTablesAsync() => RunAsync("""
            CREATE TABLE IF NOT EXISTS parley_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used int NOT NULL, PRIMARY KEY (user_id, day, what));
            CREATE TABLE IF NOT EXISTS parley_forgotten (who text PRIMARY KEY, at timestamptz NOT NULL);
            """, new { });

        public async Task<Me?> KeptAsync(string userId) =>
            await app.Files.Private.ExistsAsync(FileOf(userId)) ? JsonSerializer.Deserialize<Me>(await app.Files.Private.ReadTextAsync(FileOf(userId))) : null;

        // A temporary file, so no earlier version of it stays behind
        public Task KeepAsync(string userId, Me me, DateTimeOffset until) =>
            app.Files.Private.WriteTextAsync(FileOf(userId), JsonSerializer.Serialize(me), new AppFileWriteOptions { ExpiresAt = until, IsTemporary = true, MimeType = "application/json" });

        public async Task ClearAsync(string userId)
        {
            await app.Files.Private.DeleteFolderAsync(FolderOf(userId), permanently: true);

            // The names from before they had a file, which each table kept for itself. The platform's own values for the person stay
            await RunUnlessMissingAsync($@"DELETE FROM {StateTable} WHERE scope_key LIKE @theirs ESCAPE '\' AND stable_id NOT LIKE 'ikon.platform.%'", new { theirs = $"%:user:{userId.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}" });
        }

        public Task MarkForgottenAsync(string userId, DateTimeOffset at) => RunAsync("""
            INSERT INTO parley_forgotten (who, at) VALUES (@who, @at) ON CONFLICT (who) DO UPDATE SET at = greatest(parley_forgotten.at, excluded.at)
            """, new { who = Who(userId), at });

        public async Task<DateTimeOffset?> ForgottenAtAsync(string userId)
        {
            await using var db = await OpenAsync();
            var seconds = await db.ExecuteScalarAsync<double?>("SELECT extract(epoch FROM at)::float8 FROM parley_forgotten WHERE who = @who", new { who = Who(userId) });

            // Rounded up, so that what was begun in the same millisecond as the deletion is not kept
            return seconds is { } s ? DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Ceiling(s * 1000)) : null;
        }

        public async Task<bool> TakeAsync(string userId, DateOnly day, Costly what, int amount, int most)
        {
            await using var db = await OpenAsync();

            // One statement reads the count, compares it and adds to it, so two tables can't both take the last of a day
            return await db.ExecuteScalarAsync<int?>("""
                INSERT INTO parley_used AS u (user_id, day, what, used)
                SELECT @userId, @day::date, @what, @amount WHERE @amount >= 0 AND @amount <= @most
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = u.used + @amount WHERE u.used + @amount <= @most
                RETURNING used
                """, new { userId, day = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), what = what.ToString(), amount, most }) != null;
        }

        public async Task<int> TakeUnusedAsync(DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
        {
            await RunAsync("""
                DELETE FROM parley_used WHERE day < @day::date;
                DELETE FROM parley_forgotten WHERE at < @marksSince;
                """, new { day = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), marksSince });

            // Besides the platform's own values, the app keeps nothing else for one person in these two, so each such row is a count or a name of the old way
            await RunUnlessMissingAsync($"DELETE FROM {SharedStateTable} WHERE updated_at < @marksSince AND scope_key LIKE '%:user:%' AND stable_id NOT LIKE 'ikon.platform.%'", new { marksSince });
            return await RunUnlessMissingAsync($"DELETE FROM {StateTable} WHERE updated_at < @since AND scope_key LIKE '%:user:%' AND stable_id NOT LIKE 'ikon.platform.%'", new { since });
        }

        private static string FolderOf(string userId) => $"people/{userId}";

        private static string FileOf(string userId) => $"{FolderOf(userId)}/me.json";

        // The mark outlives the account for a day, so it holds no user id
        private static string Who(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"parley-forgotten:{userId}")));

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

        /// <returns>How many rows it changed, or 0 when the platform never made the table because nothing was saved there.</returns>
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
}
