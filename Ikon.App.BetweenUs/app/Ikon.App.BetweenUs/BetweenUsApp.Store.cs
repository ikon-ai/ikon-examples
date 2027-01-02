using Npgsql;

// What the app keeps, all of it in the app's database:
//   betweenus_used       how much of what costs a person has used on a day. Whose: that person's.
//   betweenus_choice     the two languages a person last had on their phone. Whose: that person's.
//   betweenus_kept       a transcript that both halves chose to keep: when, and in which two languages.
//   betweenus_holders    who may read a kept transcript: the owner of each phone that was in the conversation when it was saved. Whose: that person's.
//   betweenus_lines      the lines of a kept transcript, each with the owner of the phone it was said into. Whose: that person's.
//                        only_for is set on a line from before the second phone was let in, to the one holder who reads it.
//   betweenus_forgotten  when somebody deleted their data, for a day, so that no conversation keeps what was said before the deletion.
//                        It holds a hash of the user id and a time. It is not declared as personal data, because deleting the account
//                        is exactly when the mark is needed.
// A conversation that nobody chose to keep is kept nowhere: it lives in the memory of its instance and ends with it. Sound is never stored.
public partial class BetweenUsApp
{
    private sealed class Store(IApp<SessionIdentity, ClientParameters> app) : IStore
    {
        // Removes the transcripts that nobody holds any more. A transcript and its holders are written in one transaction, so one that
        // is being written is never seen without them
        private const string DeleteUnheld = """
            DELETE FROM betweenus_lines l WHERE NOT EXISTS (SELECT 1 FROM betweenus_holders h WHERE h.kept_id = l.kept_id);
            DELETE FROM betweenus_kept k WHERE NOT EXISTS (SELECT 1 FROM betweenus_holders h WHERE h.kept_id = k.id);
            """;

        private const string DropOne = """
            DELETE FROM betweenus_holders WHERE kept_id = @id;
            DELETE FROM betweenus_lines WHERE kept_id = @id;
            DELETE FROM betweenus_kept WHERE id = @id;
            """;

        public Task CreateTablesAsync() => RunAsync("""
            CREATE TABLE IF NOT EXISTS betweenus_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used int NOT NULL, PRIMARY KEY (user_id, day, what));
            CREATE TABLE IF NOT EXISTS betweenus_choice (user_id text PRIMARY KEY, near text NOT NULL, far text NOT NULL, updated_at timestamptz NOT NULL);
            CREATE TABLE IF NOT EXISTS betweenus_kept (id text PRIMARY KEY, kept_at timestamptz NOT NULL, expires_at timestamptz NOT NULL, near text NOT NULL, far text NOT NULL);
            CREATE TABLE IF NOT EXISTS betweenus_holders (kept_id text NOT NULL, user_id text NOT NULL, PRIMARY KEY (kept_id, user_id));
            CREATE INDEX IF NOT EXISTS betweenus_holders_user ON betweenus_holders (user_id);
            CREATE TABLE IF NOT EXISTS betweenus_lines (kept_id text NOT NULL, number int NOT NULL, user_id text NOT NULL, side text NOT NULL, original text NOT NULL, translation text NOT NULL, said_in text NOT NULL, put_into text NOT NULL, PRIMARY KEY (kept_id, number));
            CREATE INDEX IF NOT EXISTS betweenus_lines_user ON betweenus_lines (user_id);
            ALTER TABLE betweenus_lines ADD COLUMN IF NOT EXISTS only_for text;
            CREATE TABLE IF NOT EXISTS betweenus_forgotten (who text PRIMARY KEY, at timestamptz NOT NULL);
            """, new { });

        public async Task<bool> TakeAsync(string userId, DateOnly day, Costly what, int amount, int most)
        {
            await using var db = await OpenAsync();

            // One statement reads the count, compares it and adds to it, so two conversations can't both take the last of a day
            return await db.ExecuteScalarAsync<int?>("""
                INSERT INTO betweenus_used AS u (user_id, day, what, used)
                SELECT @userId, @day::date, @what, @amount WHERE @amount >= 0 AND @amount <= @most
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = u.used + @amount WHERE u.used + @amount <= @most
                RETURNING used
                """, new { userId, day = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), what = what.ToString(), amount, most }) != null;
        }

        public async Task<Choice?> ChoiceAsync(string userId)
        {
            await using var db = await OpenAsync();
            return await db.QuerySingleOrDefaultAsync<Choice>("SELECT near AS Near, far AS Far FROM betweenus_choice WHERE user_id = @userId", new { userId });
        }

        public Task ChooseAsync(string userId, Choice choice, DateTimeOffset at) => RunAsync("""
            INSERT INTO betweenus_choice (user_id, near, far, updated_at) VALUES (@userId, @near, @far, @at)
            ON CONFLICT (user_id) DO UPDATE SET near = excluded.near, far = excluded.far, updated_at = excluded.updated_at
            """, new { userId, near = choice.Near, far = choice.Far, at });

        public async Task WriteAsync(Kept kept, IReadOnlyCollection<string> holders, DateTimeOffset expires)
        {
            await using var db = await OpenAsync();
            await using var all = await db.BeginTransactionAsync();

            // A save that is tried again writes the same transcript, not a second one
            await db.ExecuteAsync(DropOne, new { id = kept.Id }, all);
            await db.ExecuteAsync("INSERT INTO betweenus_kept (id, kept_at, expires_at, near, far) VALUES (@Id, @At, @expires, @Near, @Far)", new { kept.Id, kept.At, expires, kept.Near, kept.Far }, all);
            await db.ExecuteAsync("INSERT INTO betweenus_holders (kept_id, user_id) VALUES (@id, @userId)", holders.Distinct().Select(userId => new { id = kept.Id, userId }), all);
            await db.ExecuteAsync(
                "INSERT INTO betweenus_lines (kept_id, number, user_id, side, original, translation, said_in, put_into, only_for) VALUES (@id, @Number, @By, @side, @Original, @Translation, @From, @To, @OnlyFor)",
                kept.Lines.Select(l => new { id = kept.Id, l.Number, l.By, side = l.Side.ToString(), l.Original, l.Translation, l.From, l.To, l.OnlyFor }), all);
            await all.CommitAsync();
        }

        public async Task<IReadOnlyList<KeptTitle>> TitlesAsync(string userId, DateTimeOffset now)
        {
            await using var db = await OpenAsync();
            var rows = await db.QueryAsync<HeadRow>("""
                SELECT k.id AS Id, k.kept_at AS At, k.near AS Near, k.far AS Far, (SELECT count(*) FROM betweenus_lines l WHERE l.kept_id = k.id AND (l.only_for IS NULL OR l.only_for = @userId)) AS Lines
                FROM betweenus_kept k JOIN betweenus_holders h ON h.kept_id = k.id
                WHERE h.user_id = @userId AND k.expires_at > @now
                ORDER BY k.kept_at DESC LIMIT 100
                """, new { userId, now });
            return [.. rows.Select(r => new KeptTitle(r.Id, new DateTimeOffset(DateTime.SpecifyKind(r.At, DateTimeKind.Utc)), r.Near, r.Far, (int)r.Lines))];
        }

        public async Task<Kept?> ReadAsync(string userId, string id, DateTimeOffset now, DateTimeOffset expires)
        {
            await using var db = await OpenAsync();

            // Only for somebody who holds it. Reading it keeps it for another while
            var found = await db.QuerySingleOrDefaultAsync<HeadRow>("""
                UPDATE betweenus_kept k SET expires_at = @expires
                WHERE k.id = @id AND k.expires_at > @now AND EXISTS (SELECT 1 FROM betweenus_holders h WHERE h.kept_id = k.id AND h.user_id = @userId)
                RETURNING k.id AS Id, k.kept_at AS At, k.near AS Near, k.far AS Far
                """, new { userId, id, now, expires });

            if (found == null)
            {
                return null;
            }

            // A line from before the second phone was let in is read by the first phone's owner only
            var lines = await db.QueryAsync<LineRow>(
                """
                SELECT number AS Number, side AS Side, user_id AS By, original AS Original, translation AS Translation, said_in AS SaidIn, put_into AS PutInto, only_for AS OnlyFor
                FROM betweenus_lines WHERE kept_id = @id AND (only_for IS NULL OR only_for = @userId) ORDER BY number
                """, new { id, userId });
            return new Kept(found.Id, new DateTimeOffset(DateTime.SpecifyKind(found.At, DateTimeKind.Utc)), found.Near, found.Far,
                [.. lines.Select(l => new KeptLine(l.Number, Enum.Parse<Side>(l.Side), l.By, l.Original, l.Translation, l.SaidIn, l.PutInto, l.OnlyFor))]);
        }

        public Task LetGoAsync(string userId, string id) => RunInOneAsync($"""
            DELETE FROM betweenus_holders WHERE kept_id = @id AND user_id = @userId;
            DELETE FROM betweenus_lines WHERE kept_id = @id AND only_for = @userId;
            {DeleteUnheld}
            """, new { userId, id });

        public Task TakeOutAsync(string id, string userId) => RunInOneAsync($"""
            DELETE FROM betweenus_holders WHERE kept_id = @id AND user_id = @userId;
            DELETE FROM betweenus_lines WHERE kept_id = @id AND (user_id = @userId OR only_for = @userId);
            {DeleteUnheld}
            """, new { userId, id });

        public Task DropAsync(string id) => RunInOneAsync(DropOne, new { id });

        public Task ClearAsync(string userId) => RunInOneAsync($"""
            DELETE FROM betweenus_choice WHERE user_id = @userId;
            DELETE FROM betweenus_holders WHERE user_id = @userId;
            DELETE FROM betweenus_lines WHERE user_id = @userId OR only_for = @userId;
            {DeleteUnheld}
            """, new { userId });

        public Task MarkForgottenAsync(string userId, DateTimeOffset at) => RunAsync("""
            INSERT INTO betweenus_forgotten (who, at) VALUES (@who, @at) ON CONFLICT (who) DO UPDATE SET at = greatest(betweenus_forgotten.at, excluded.at)
            """, new { who = Who(userId), at });

        public async Task<DateTimeOffset?> ForgottenAtAsync(string userId)
        {
            await using var db = await OpenAsync();
            var seconds = await db.ExecuteScalarAsync<double?>("SELECT extract(epoch FROM at)::float8 FROM betweenus_forgotten WHERE who = @who", new { who = Who(userId) });

            // Rounded up, so that what was begun in the same millisecond as the deletion is not kept
            return seconds is { } s ? DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Ceiling(s * 1000)) : null;
        }

        public async Task<int> SweepAsync(DateTimeOffset now, DateTimeOffset since, DateOnly today, DateTimeOffset marksSince)
        {
            await using var db = await OpenAsync();
            await using var all = await db.BeginTransactionAsync();
            await db.ExecuteAsync("DELETE FROM betweenus_holders h USING betweenus_kept k WHERE k.id = h.kept_id AND k.expires_at <= @now", new { now }, all);
            var deleted = await db.ExecuteScalarAsync<long>($"""
                WITH gone AS (DELETE FROM betweenus_kept k WHERE NOT EXISTS (SELECT 1 FROM betweenus_holders h WHERE h.kept_id = k.id) RETURNING 1)
                SELECT count(*) FROM gone
                """, transaction: all);
            await db.ExecuteAsync("""
                DELETE FROM betweenus_lines l WHERE NOT EXISTS (SELECT 1 FROM betweenus_kept k WHERE k.id = l.kept_id);
                DELETE FROM betweenus_choice WHERE updated_at < @since;
                DELETE FROM betweenus_used WHERE day < @day::date;
                DELETE FROM betweenus_forgotten WHERE at < @marksSince;
                """, new { since, day = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), marksSince }, all);
            await all.CommitAsync();
            return (int)deleted;
        }

        private sealed class HeadRow
        {
            public string Id { get; set; } = "";
            public DateTime At { get; set; }
            public string Near { get; set; } = "";
            public string Far { get; set; } = "";
            public long Lines { get; set; }
        }

        private sealed class LineRow
        {
            public int Number { get; set; }
            public string Side { get; set; } = "";
            public string By { get; set; } = "";
            public string Original { get; set; } = "";
            public string Translation { get; set; } = "";
            public string SaidIn { get; set; } = "";
            public string PutInto { get; set; } = "";
            public string? OnlyFor { get; set; }
        }

        // The mark outlives the account for a day, so it holds no user id
        private static string Who(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"betweenus-forgotten:{userId}")));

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

        private async Task RunInOneAsync(string sql, object values)
        {
            await using var db = await OpenAsync();
            await using var all = await db.BeginTransactionAsync();
            await db.ExecuteAsync(sql, values, all);
            await all.CommitAsync();
        }
    }
}
