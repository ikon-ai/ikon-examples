using Npgsql;

/// <summary>
/// What is kept, in the app's database:
///   islet_island   the programs on a person's island and where they stand. Whose: that person's.
///   islet_used     how many tries a person has asked of the painter today. Whose: that person's.
///   islet_deleted  when an account was deleted, for a day, so that the person's own instance keeps no painting that was on its way then.
///                  It holds a hash of the user id and a time. It is not declared as personal data, because deleting the account is
///                  exactly when the mark is needed.
/// An island that was never changed has no row.
/// </summary>
public partial class IsletApp
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Thing>> _things = new([]);

    // One change at a time, so that two presses can't both save over what was there
    private readonly SemaphoreSlim _changing = new(1, 1);

    // Goes up when the person deletes their data. A painting that began before then is not put down
    private int _deletions;
    private bool _hasTables;

    // Where the platform keeps per-user values when it keeps them in the database (Ikon.App's StorageStatePersistence): one row for each
    // value, with the scope key "<app hash>:<hash of the session identity>:user:<user id>". The app hash is the first 16 hex digits of
    // the SHA-256 of the app class's full name. When the platform keeps them as files instead, each is in its user's own part of the
    // app's files, which can be listed only with that user's id. The app does not know the ids of people who never came back, so it
    // can't reach those files, and the platform deletes them with the account
    private const string StateTable = "ikon_reactive_storage";
    private static readonly string StateScope = $"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(typeof(IsletApp).FullName ?? nameof(IsletApp))))[..16]}:%:user:%";

    // The mark outlives the account for a day, so it holds no user id
    private static string Who(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"islet-deleted:{userId}")));

    private IReadOnlyList<Thing> Things => _things.Value;

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();

        if (!_hasTables)
        {
            await connection.ExecuteAsync("""
                CREATE TABLE IF NOT EXISTS islet_island (user_id text PRIMARY KEY, save jsonb NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
                CREATE TABLE IF NOT EXISTS islet_used (user_id text NOT NULL, day date NOT NULL, tries integer NOT NULL, PRIMARY KEY (user_id, day));
                CREATE TABLE IF NOT EXISTS islet_deleted (who text PRIMARY KEY, at timestamptz NOT NULL);
                """);
            _hasTables = true;
        }

        return connection;
    }

    /// <summary>The person's island, which this also marks as visited today. A new island when they have none.</summary>
    private async Task<IReadOnlyList<Thing>> LoadAsync(string userId)
    {
        await using var db = await OpenAsync();
        var json = await db.QueryFirstOrDefaultAsync<string>("UPDATE islet_island SET seen_at = now() WHERE user_id = @userId RETURNING save::text", new { userId });

        if (json != null && JsonSerializer.Deserialize<IslandSave>(json) is { Version: IslandSave.CurrentVersion } save)
        {
            return save.Things;
        }

        var fresh = Island.Fresh().Things;

        // Islands were first kept as the person's own state. One that was changed moves to the database on the next visit. The state
        // is waited for: a fresh island shown too early would be saved over the old one by the first change
        if (json == null)
        {
            await _save.LoadForAsync(userId);
        }

        if (json == null && _save.ValueFor(userId) is { Version: IslandSave.CurrentVersion } old)
        {
            var isChanged = !old.Things.SequenceEqual(fresh);

            if (isChanged)
            {
                await KeepAsync(db, userId, old.Things, DateTimeOffset.UtcNow);
            }

            _save.ClearFor(userId);
            return isChanged ? old.Things : fresh;
        }

        return fresh;
    }

    /// <param name="begun">When the person did what led to this. The account may be deleted in another instance while a painting is on its way.</param>
    /// <returns>False when the account was deleted since then. The check and the save are one statement, and nothing is saved.</returns>
    private static async Task<bool> KeepAsync(DbConnection db, string userId, IReadOnlyList<Thing> things, DateTimeOffset begun) =>
        await db.ExecuteAsync("""
            INSERT INTO islet_island (user_id, save)
            SELECT @userId, @save::jsonb WHERE NOT EXISTS (SELECT 1 FROM islet_deleted WHERE who = @who AND at >= @begun)
            ON CONFLICT (user_id) DO UPDATE SET save = excluded.save, seen_at = now()
            """, new { userId, who = Who(userId), begun, save = JsonSerializer.Serialize(new IslandSave { Version = IslandSave.CurrentVersion, Things = things }) }) > 0;

    /// <summary>
    /// Every change to the island goes through here, so every change is saved before it shows. A move, a change or a removal can be
    /// taken back. Putting a new thing down and Undo itself can't.
    /// </summary>
    /// <param name="deletions"><see cref="_deletions"/> when the work that led to this change began, for work that takes long.</param>
    /// <param name="begun">When that work began, when it takes long. Now otherwise.</param>
    private async Task ChangeAsync(Func<IReadOnlyList<Thing>, IReadOnlyList<Thing>> change, bool canUndo = true, int? deletions = null, DateTimeOffset? begun = null)
    {
        begun ??= DateTimeOffset.UtcNow;

        await _changing.WaitAsync();

        try
        {
            if (deletions != null && deletions != _deletions)
            {
                return;
            }

            var before = Things;
            var after = change(before);

            await using (var db = await OpenAsync())
            {
                // The account was deleted while this was on its way
                if (!await KeepAsync(db, UserId, after, begun.Value))
                {
                    return;
                }
            }

            _things.Value = after;
            _before.Value = canUndo ? new IslandSave { Version = IslandSave.CurrentVersion, Things = before } : null;
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Counts one more try of today, and checks it, in one statement: two pages can't both get the last one.</summary>
    /// <returns>Why the person doesn't get this try, or null.</returns>
    private async Task<string?> WhyNotTryAsync(string userId)
    {
        await using var db = await OpenAsync();
        var used = await db.QueryFirstAsync<int>("""
            INSERT INTO islet_used (user_id, day, tries) VALUES (@userId, @day, 1)
            ON CONFLICT (user_id, day) DO UPDATE SET tries = islet_used.tries + 1 RETURNING tries
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow) });
        return Allowance.WhyNot(used);
    }

    /// <summary>Deletes a person's island. What they have asked of the painter today stays: deleting it would give them a new day.</summary>
    private async Task ForgetAsync(string userId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("DELETE FROM islet_island WHERE user_id = @userId", new { userId });
    }

    private async Task DeleteMineAsync()
    {
        _chosen.Value = null;
        _problem.Value = null;
        _painting?.Cancel();
        await _changing.WaitAsync();

        try
        {
            _deletions++;
            await ForgetAsync(UserId);
            _save.ClearFor(UserId);
            var fresh = Island.Fresh().Things;
            await Task.WhenAll(fresh.Select(async thing => await PictureAsync(thing.Program)));
            _things.Value = fresh;
            _before.Value = null;

            foreach (var program in _paintings.Keys.Except(fresh.Select(thing => thing.Program)).ToList())
            {
                _paintings.Remove(program);
            }
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>
    /// Runs when an account is deleted, in an instance that is nobody's. The platform deletes the account's rows itself. This leaves the
    /// mark first, which keeps the person's own instance from saving a painting that is still on its way, and deletes the island as
    /// "Delete my data" does.
    /// </summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args)
    {
        await using (var db = await OpenAsync())
        {
            await db.ExecuteAsync("INSERT INTO islet_deleted (who, at) VALUES (@who, now()) ON CONFLICT (who) DO UPDATE SET at = excluded.at", new { who = Who(args.UserId) });
        }

        await ForgetAsync(args.UserId);
    }

    /// <summary>Deletes the islands that nobody has visited for 90 days, and the counts of days gone by.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var islands = await db.ExecuteAsync("DELETE FROM islet_island WHERE seen_at < now() - @lifetime", new { lifetime = Lifetime });
        await db.ExecuteAsync("DELETE FROM islet_used WHERE day < current_date - 1; DELETE FROM islet_deleted WHERE at < now() - interval '1 day'");
        islands += await ForgetOldStateAsync(db, DateTimeOffset.UtcNow - Lifetime);

        if (islands > 0)
        {
            Log.Instance.Info($"{islands} islands that nobody visited for {Lifetime.Days} days were deleted");
        }
    }

    /// <summary>
    /// Deletes the islands from before they had a table, of people who have not come since <paramref name="since"/>. Such an island
    /// moves to the table when its person comes, so what is still there after that long belongs to somebody who never returned.
    /// </summary>
    /// <returns>How many rows.</returns>
    private static async Task<int> ForgetOldStateAsync(DbConnection db, DateTimeOffset since)
    {
        try
        {
            // The app keeps nothing else for one person there, so every such row is an old island
            return await db.ExecuteAsync($"DELETE FROM {StateTable} WHERE updated_at < @since AND scope_key LIKE @scope", new { since, scope = StateScope });
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            // The platform keeps these values as files, which the app can't list for people who never came back
            return 0;
        }
    }
}
