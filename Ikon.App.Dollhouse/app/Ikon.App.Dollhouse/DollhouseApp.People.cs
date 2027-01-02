using Npgsql;

/// <summary>What the app knows about each person besides their house: when they were last here, what the AI did for them today, and how often they deleted their data.</summary>
public partial class DollhouseApp
{
    // The table the platform keeps persistent state in: the houses and the lists of photos. Before the app's state was in its
    // database they were files in this folder, and the platform left them there when it copied them
    private const string StateTable = "ikon_reactive_storage";
    private const string StateFolder = "reactive-storage/";

    // Held while work that began earlier is kept, and while a person's data is deleted, so that neither happens in the middle of the other
    private readonly SemaphoreSlim _keeping = new(1, 1);

    private sealed record PersonRow(int Day, int Photos, int Rooms, int Epoch);

    private readonly ClientReactive<bool> _about = new(false);

    private async Task<DbConnection> ConnectAsync()
    {
        var db = await app.DatabaseAsync();
        await db.OpenAsync();
        return db;
    }

    private async Task CreateTableAsync()
    {
        await using var db = await ConnectAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS dollhouse_person (
                user_id text PRIMARY KEY, day integer NOT NULL DEFAULT 0, photos integer NOT NULL DEFAULT 0, rooms integer NOT NULL DEFAULT 0,
                epoch integer NOT NULL DEFAULT 0, seen_at timestamptz NOT NULL DEFAULT now());
            """);
    }

    private async Task<PersonRow> SeenAsync(DbConnection db, string userId) => await db.QuerySingleAsync<PersonRow>("""
        INSERT INTO dollhouse_person (user_id) VALUES (@userId) ON CONFLICT (user_id) DO UPDATE SET seen_at = now()
        RETURNING day AS Day, photos AS Photos, rooms AS Rooms, epoch AS Epoch
        """, new { userId });

    /// <summary>Counts something the AI is about to do for a person, if today still has room for it. Checking and counting are one step: the count is saved only if nothing else changed it meanwhile.</summary>
    /// <returns>How often the person had deleted their data, for <see cref="MaySaveAsync"/>.</returns>
    /// <exception cref="UserException">The person has had enough of it today.</exception>
    private async Task<int> UseAsync(string userId, Func<Allowance, string?> whyNot, Func<Allowance, Allowance> use)
    {
        await using var db = await ConnectAsync();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var row = await SeenAsync(db, userId);
            var today = new Allowance(row.Day, row.Photos, row.Rooms).On(DateOnly.FromDateTime(DateTime.UtcNow).DayNumber);

            if (whyNot(today) is { } reason)
            {
                throw new UserException(reason);
            }

            var changed = await db.ExecuteAsync("""
                UPDATE dollhouse_person SET day = @Day, photos = @Photos, rooms = @Rooms WHERE user_id = @userId AND day = @wasDay AND photos = @wasPhotos AND rooms = @wasRooms
                """, new { use(today).Day, use(today).Photos, use(today).Rooms, userId, wasDay = row.Day, wasPhotos = row.Photos, wasRooms = row.Rooms });

            if (changed == 1)
            {
                return row.Epoch;
            }
        }

        throw new InvalidOperationException("Could not save the day's count, because it kept changing");
    }

    /// <summary>Whether what was begun at <paramref name="epoch"/> may still be saved: not when its person has deleted their data or their account since.</summary>
    private async Task<bool> MaySaveAsync(string userId, int epoch)
    {
        await using var db = await ConnectAsync();
        return Keeping.MaySave(await db.QuerySingleOrDefaultAsync<int?>("SELECT epoch FROM dollhouse_person WHERE user_id = @userId", new { userId }), epoch);
    }

    /// <summary>Deletes the house, the undo list and the photos of the person who presses. Only today's count stays, because otherwise a person could start the daily limit again by deleting their data.</summary>
    private async Task DeleteMineAsync()
    {
        var userId = UserId;
        _working?.Cancel();
        await _keeping.WaitAsync();

        try
        {
            await using (var db = await ConnectAsync())
            {
                await db.ExecuteAsync("INSERT INTO dollhouse_person (user_id, epoch) VALUES (@userId, 1) ON CONFLICT (user_id) DO UPDATE SET epoch = dollhouse_person.epoch + 1", new { userId });
            }

            _saved.SetFor(userId, null);
            _photos.SetFor(userId, []);
            _before.Clear();
            await DeleteFilesAsync(userId);
        }
        finally
        {
            _keeping.Release();
        }

        _about.Value = false;
        _album.Value = false;
        _open.Value = null;
        _chosen.Value = null;
        _room.Value = null;

        lock (_showing)
        {
            Show(_first);
        }
    }

    private Task DeleteFilesAsync(string userId) => app.Files.Private.DeleteFolderAsync($"users/{userId}", permanently: true);

    /// <summary>The house, the list of photos and the row in dollhouse_person are deleted by IKON itself. The photos' files are not.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => DeleteFilesAsync(args.UserId);

    [Scheduled(Daily = "04:20", TimeZone = "UTC")]
    internal async Task ForgetOldAsync()
    {
        await using var db = await ConnectAsync();
        var candidates = (await db.QueryAsync<string>("SELECT user_id FROM dollhouse_person WHERE seen_at < now() - @Lifetime ORDER BY seen_at LIMIT 500", new { Keeping.Lifetime })).ToList();
        var old = new List<string>();

        foreach (var userId in candidates)
        {
            // The row goes first, and only if the person is still away: somebody who came back since the list was read keeps everything.
            // If the rest fails, the person has no row, and their things are found by their own age below
            if (await db.ExecuteAsync("DELETE FROM dollhouse_person WHERE user_id = @userId AND seen_at < now() - @Lifetime", new { userId, Keeping.Lifetime }) == 0)
            {
                continue;
            }

            // The house and the list of photos are the person's own state, under their own instance
            await app.EraseUserStateAsync(userId);
            await DeleteFilesAsync(userId);
            old.Add(userId);
        }

        // People who were last here before the table dollhouse_person existed have no row, so the app goes by the age of their files and saved values
        var known = (await db.QueryAsync<string>("SELECT user_id FROM dollhouse_person")).ToHashSet();
        var files = (await app.Files.Private.ListAsync("users")).Where(f => !f.IsShipped).Select(f => (f.Path, f.LastModified ?? DateTimeOffset.UtcNow));
        var folders = Keeping.OldFolders(files, known, DateTimeOffset.UtcNow);

        foreach (var folder in folders)
        {
            await app.Files.Private.DeleteFolderAsync(folder, permanently: true);
        }

        var state = 0;

        try
        {
            state = await db.ExecuteAsync(
                $"DELETE FROM {StateTable} s WHERE s.updated_at < now() - @Lifetime AND s.scope_key LIKE '%:user:%' AND NOT EXISTS (SELECT 1 FROM dollhouse_person p WHERE strpos(s.scope_key, p.user_id) > 0)",
                new { Keeping.Lifetime });
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            // Nothing was ever saved there, so there is nothing to delete
        }

        // The platform files every person's values of an app under one owner, which it names after the app's class, in a folder named
        // after the person. Somebody with a row is judged by their last visit above, so only the files of people without one go by their age
        var owner = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(typeof(DollhouseApp).FullName ?? nameof(DollhouseApp))))[..16];
        var left = new List<AssetUri>();

        await foreach (var file in Asset.Instance.EnumerateAsync(new AssetQuery(AssetClass.CloudFilePrivate) { UserId = owner, FolderPrefix = StateFolder }))
        {
            if (Keeping.IsLeft(file.Metadata.LastModified, DateTimeOffset.UtcNow) && !file.AssetUri.Path.Split('/').Any(known.Contains))
            {
                left.Add(file.AssetUri);
            }
        }

        foreach (var file in left)
        {
            await Asset.Instance.DeleteAsync(file, permanently: true);
        }

        state += left.Count;

        if (old.Count > 0 || folders.Count > 0 || state > 0)
        {
            Log.Instance.Info($"Deleted {old.Count} houses that nobody opened for {Keeping.Lifetime.Days} days, and {folders.Count} photo folders and {state} saved values of the same age from people without a row");
        }
    }
}
