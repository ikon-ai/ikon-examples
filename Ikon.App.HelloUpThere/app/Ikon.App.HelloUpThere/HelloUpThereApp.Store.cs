/// <param name="Away">How long nobody has looked at it.</param>
public sealed record KeptWorld(string Id, string OwnerKey, World World, bool IsShared, TimeSpan Away);

// What the app keeps:
//   sky_world  one world as it was when somebody last looked at it. Whose: the person who came to it first.
//              Friends who help with it are in it only by a key made from their id, with the name they gave.
//   sky_visitor    what a person is called, once it has been checked. Whose: that person's.
//   sky_used       how much of what costs money a person has used today. Whose: that person's.
//   sky_forgotten  the key of somebody who asked to be forgotten, for two days, until every open world has heard of it.
public partial class HelloUpThereApp
{
    private sealed record WorldRow(string Id, string OwnerId, string World, bool IsShared, double Seconds);

    private sealed record ForgottenRow(string Key, DateTime At);

    private const string Select = "SELECT id AS Id, owner_id AS OwnerId, world::text AS World, is_shared AS IsShared, extract(epoch FROM now() - at)::float8 AS Seconds FROM sky_world";

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>Runs one statement, and once more when the connection was gone.</summary>
    private async Task<T> AskDatabaseAsync<T>(Func<DbConnection, Task<T>> ask)
    {
        try
        {
            await using var db = await OpenAsync();
            return await ask(db);
        }
        catch (DbException e) when (e.IsTransient)
        {
            Log.Instance.Debug($"Retrying a database statement after a lost connection: {e.Message}");
            await using var db = await OpenAsync();
            return await ask(db);
        }
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS sky_world (id text PRIMARY KEY, owner_id text NOT NULL UNIQUE, world jsonb NOT NULL, is_shared boolean NOT NULL DEFAULT false, at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS sky_visitor (user_id text PRIMARY KEY, name text NOT NULL, seen_at timestamptz NOT NULL DEFAULT now());
            CREATE TABLE IF NOT EXISTS sky_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            CREATE TABLE IF NOT EXISTS sky_forgotten (key text PRIMARY KEY, at timestamptz NOT NULL);
            """);
    }

    private async Task<KeptWorld?> FindWorldAsync(string id) =>
        Read(await AskDatabaseAsync(db => db.QueryFirstOrDefaultAsync<WorldRow>($"{Select} WHERE id = @id", new { id })));

    private async Task<KeptWorld?> FindWorldOfAsync(string userId) =>
        Read(await AskDatabaseAsync(db => db.QueryFirstOrDefaultAsync<WorldRow>($"{Select} WHERE owner_id = @userId", new { userId })));

    private static KeptWorld? Read(WorldRow? row) => row == null ? null : new KeptWorld(row.Id, KeyOf(row.OwnerId), JsonSerializer.Deserialize<World>(row.World)!, row.IsShared, TimeSpan.FromSeconds(row.Seconds));

    private async Task AddWorldAsync(string id, string userId, World world)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("INSERT INTO sky_world (id, owner_id, world) VALUES (@id, @userId, @json::jsonb)", new { id, userId, json = JsonSerializer.Serialize(world) });
    }

    /// <summary>Writes a world down, without those who asked to be forgotten meanwhile. A world that was deleted stays deleted, and everybody in it is sent away.</summary>
    private async Task KeepAsync(LiveWorld live)
    {
        if (!live.IsKept)
        {
            return;
        }

        try
        {
            var gone = new List<int>();
            var isThere = await AskDatabaseAsync(async db =>
            {
                await using var change = await db.BeginTransactionAsync();

                // Somebody who deletes their data waits here, and then finds this version of the world
                if (await db.QueryFirstOrDefaultAsync<string>("SELECT id FROM sky_world WHERE id = @Id FOR UPDATE", new { live.Id }, change) == null)
                {
                    return false;
                }

                var keys = live.Read(w => w.Gods.Select(g => g.Key).ToArray());
                var forgotten = await db.QueryAsync<ForgottenRow>("SELECT key AS Key, at AS At FROM sky_forgotten WHERE key = ANY(@keys)", new { keys }, change);
                gone.AddRange(live.Forget(forgotten.Select(f => new Forgotten(f.Key, new DateTimeOffset(f.At, TimeSpan.Zero)))));
                await db.ExecuteAsync("UPDATE sky_world SET world = @json::jsonb, at = now() WHERE id = @Id", new { live.Id, json = live.Read(w => JsonSerializer.Serialize(w)) }, change);
                await change.CommitAsync();
                return true;
            });

            // It may have been given to its owner alone while this ran. Otherwise its owner has deleted it, and they know
            if (!isThere && live.IsKept)
            {
                live.IsKept = false;
                var owners = live.Clients.Where(c => live.GodOf(c) == live.OwnerKey).ToList();
                SendAway(live.Clients.Except(owners), isLost: true);
                SendAway(owners, isLost: false);
            }

            SendAway(gone, isLost: false);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"World {live.Id} could not be saved: {e}");
        }
    }

    private async Task ShareWorldAsync(string id)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("UPDATE sky_world SET is_shared = true WHERE id = @id", new { id });
    }

    private async Task UnshareWorldAsync(string id, string newId)
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("UPDATE sky_world SET is_shared = false, id = @newId WHERE id = @id", new { id, newId });
    }

    private async Task<string?> FindNameAsync(string userId) =>
        await AskDatabaseAsync(db => db.QueryFirstOrDefaultAsync<string>("UPDATE sky_visitor SET seen_at = now() WHERE user_id = @userId RETURNING name", new { userId }));

    /// <param name="name">A name that has been checked.</param>
    /// <returns>False when the person asked to be forgotten after they had asked for the name.</returns>
    private async Task<bool> SaveNameAsync(string userId, string name, DateTimeOffset askedAt)
    {
        await using var db = await OpenAsync();
        await using var change = await db.BeginTransactionAsync();
        await LockPersonAsync(db, change, userId);
        var isSaved = await db.ExecuteAsync("""
            INSERT INTO sky_visitor (user_id, name) SELECT @userId, @name WHERE NOT EXISTS (SELECT 1 FROM sky_forgotten WHERE key = @key AND at >= @askedAt)
            ON CONFLICT (user_id) DO UPDATE SET name = EXCLUDED.name
            """, new { userId, name, key = KeyOf(userId), askedAt }, change) > 0;
        await change.CommitAsync();
        return isSaved;
    }

    /// <summary>Whoever saves something about a person and whoever deletes it wait for each other.</summary>
    private static Task LockPersonAsync(DbConnection db, DbTransaction change, string userId) => db.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtext(@userId))", new { userId }, change);

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        var used = await AskDatabaseAsync(db => db.QueryFirstAsync<int>("""
            INSERT INTO sky_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = sky_used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() }));
        return Allowance.WhyNot(what, used);
    }

    /// <summary>
    /// Deletes a person's world and name and takes them out of the worlds of others, except for what they have used today: deleting it would give them a new day.
    /// A world that is open somewhere could still be written down with them in it, so sky_forgotten tells <see cref="KeepAsync"/> to take them out first.
    /// </summary>
    private async Task DeletePersonAsync(string userId)
    {
        var forgotten = new Forgotten(KeyOf(userId), DateTimeOffset.UtcNow);
        await using var db = await OpenAsync();
        await using (var change = await db.BeginTransactionAsync())
        {
            await LockPersonAsync(db, change, userId);
            await db.ExecuteAsync("""
                INSERT INTO sky_forgotten (key, at) VALUES (@Key, @At) ON CONFLICT (key) DO UPDATE SET at = EXCLUDED.at;
                DELETE FROM sky_world WHERE owner_id = @userId;
                DELETE FROM sky_visitor WHERE user_id = @userId;
                """, new { forgotten.Key, forgotten.At, userId }, change);
            await change.CommitAsync();
        }

        foreach (var id in (await db.QueryAsync<string>("SELECT id FROM sky_world WHERE world::text LIKE @like", new { like = $"%{forgotten.Key}%" })).ToList())
        {
            await using var change = await db.BeginTransactionAsync();

            if (Read(await db.QueryFirstOrDefaultAsync<WorldRow>($"{Select} WHERE id = @id FOR UPDATE", new { id }, change)) is { World: var world } && Forget.Those(world, [forgotten]).Count > 0)
            {
                await db.ExecuteAsync("UPDATE sky_world SET world = @json::jsonb WHERE id = @id", new { id, json = JsonSerializer.Serialize(world) }, change);
            }

            await change.CommitAsync();
        }
    }

    /// <summary>Deletes what nobody has used for 90 days.</summary>
    [Scheduled(Daily = "03:30", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM sky_used WHERE day < current_date - 1;
            DELETE FROM sky_forgotten WHERE at < now() - interval '2 days';
            DELETE FROM sky_world WHERE at < now() - interval '90 days';
            DELETE FROM sky_visitor WHERE seen_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} rows that nobody has used for long");
        }
    }
}
