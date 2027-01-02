using Npgsql;

// What the app keeps:
//   stampede_used       how much of what costs money a person has used on a day. Whose: that person's. Deleted the night after the day.
//   stampede_forgotten  when somebody deleted their data, for a day, so that no room shows a name it was checking then. It holds a hash of
//                       the user id and a time. It is not declared as personal data, because deleting the account is exactly when the
//                       mark is needed.
// A herd, its names and its points are kept nowhere: they live in the memory of their room and end with it.
public partial class StampedeApp
{
    private sealed class Store(IApp<SessionIdentity, ClientParameters> app) : IStore
    {
        private readonly Lock _making = new();
        private Task? _tables;

        /// <summary>
        /// Makes the tables once, when something first uses one. A room starts without the database, because the game itself needs none. When
        /// making them failed, the next use tries again.
        /// </summary>
        private Task ReadyAsync()
        {
            lock (_making)
            {
                return _tables is { IsFaulted: false, IsCanceled: false } made ? made : _tables = CreateTablesAsync();
            }
        }

        private async Task CreateTablesAsync()
        {
            await using var connection = await app.DatabaseAsync();
            await connection.OpenAsync();
            await connection.ExecuteAsync("""
                CREATE TABLE IF NOT EXISTS stampede_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
                CREATE TABLE IF NOT EXISTS stampede_forgotten (who text PRIMARY KEY, at timestamptz NOT NULL);
                """);
        }

        public async Task<int> CountAsync(string userId, DateOnly day, Costly what)
        {
            await using var db = await OpenAsync();

            // One statement, so that two pages of one person can't both get the last one
            return await db.QueryFirstAsync<int>("""
                INSERT INTO stampede_used (user_id, day, what, used) VALUES (@userId, @day::date, @what, 1)
                ON CONFLICT (user_id, day, what) DO UPDATE SET used = stampede_used.used + 1 RETURNING used
                """, new { userId, day = Day(day), what = what.ToString() });
        }

        public Task MarkForgottenAsync(string userId, DateTimeOffset at) => RunAsync("""
            INSERT INTO stampede_forgotten (who, at) VALUES (@who, @at) ON CONFLICT (who) DO UPDATE SET at = greatest(stampede_forgotten.at, excluded.at)
            """, new { who = Who(userId), at });

        public async Task<IReadOnlyDictionary<string, DateTimeOffset>> ForgottenAtAsync(IReadOnlyCollection<string> userIds)
        {
            var whos = userIds.ToDictionary(Who, id => id, StringComparer.Ordinal);
            await using var db = await OpenAsync();
            var marks = await db.QueryAsync<(string Who, double Seconds)>("SELECT who, extract(epoch FROM at)::float8 FROM stampede_forgotten WHERE who = ANY(@whos)", new { whos = whos.Keys.ToArray() });

            // Rounded up, so that what was begun in the same millisecond as the deletion is not shown
            return marks.ToDictionary(m => whos[m.Who], m => DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Ceiling(m.Seconds * 1000)), StringComparer.Ordinal);
        }

        public async Task<int> TakeOldAsync(DateOnly today, DateTimeOffset marksSince)
        {
            await using var db = await OpenAsync();
            return await db.ExecuteAsync("""
                DELETE FROM stampede_used WHERE day < @day::date;
                DELETE FROM stampede_forgotten WHERE at < @marksSince;
                """, new { day = Day(today), marksSince });
        }

        // The mark outlives the account for a day, so it holds no user id
        private static string Who(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"stampede-forgotten:{userId}")));

        private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private async Task<DbConnection> OpenAsync()
        {
            await ReadyAsync();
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

    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId);

    // "Delete my data" on the first page and the deletion of an account run in an instance that has no herd, and a person can be in several rooms
    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly Keeper _keeper = new(new Store(app), TimeProvider.System);

    /// <summary>When somebody's data was deleted, as this room saw it, so that a name which was being checked at that moment isn't shown afterwards.</summary>
    private readonly ConcurrentDictionary<string, long> _forgotten = new();

    private bool WasForgottenSince(string userId, long began) => _forgotten.TryGetValue(userId, out var at) && at >= began;

    /// <summary>Takes the person's animal out of the herd of this room, with its name and points.</summary>
    private void ForgetHere(string userId)
    {
        _forgotten[userId] = Stopwatch.GetTimestamp();
        _since.TryRemove(userId, out _);
        List<int> pages;

        lock (_gate)
        {
            _show.Herd.Remove(userId);
            pages = [.. _keys.Where(k => k.Value == userId).Select(k => k.Key)];
            pages.ForEach(page => _keys.Remove(page));
        }

        pages.ForEach(page => Tell(page, new Mine(-1, 0, 0, null, Standing.Out)));
    }

    /// <summary>
    /// Takes the person out of every running herd, and marks the deletion for rooms that are checking their name. What they have used today
    /// stays: deleting it would give them a new day.
    /// </summary>
    private async Task ForgetEverywhereAsync(string userId)
    {
        ForgetHere(userId);

        try
        {
            await _keeper.ForgetAsync(userId);
        }
        finally
        {
            // The rooms are told also when the mark could not be written
            await SomebodyForgotten.PublishAsync(new Forgotten(userId));
        }
    }

    private async Task ForgetMeAsync()
    {
        await ForgetEverywhereAsync(ReactiveScope.UserId);
        _nameDraft.Value = "";
        _isNaming.Value = false;
        _problem.Value = null;
        _notice.Value = null;
        _isDeleted.Value = true;
    }

    /// <summary>The platform deletes the account's rows of the counts itself. This does the rest of "Delete my data": the mark, and the herds that are running.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => ForgetEverywhereAsync(args.UserId);

    /// <summary>Deletes the counts of days that are over and the marks of deletions older than a day.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        var rows = await _keeper.CleanAsync();

        if (rows > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {rows} counts and marks of days that are over");
        }
    }
}
