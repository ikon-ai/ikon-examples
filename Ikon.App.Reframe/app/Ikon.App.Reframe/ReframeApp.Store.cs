using Npgsql;

// What the app keeps:
//   reframe_video  one row for each stored video: whose it is, where its file is, and its crop. Whose: that person's.
//   reframe_used   how much of what costs money a person has used today. Whose: that person's.
//   reframe_sweep  when the clean-up first ran with the rule that deletes files no row points at. Nobody's.
// The files are under users/{user id}/ in the app's private files.
public partial class ReframeApp
{
    private sealed record VideoRow(string UserId, string Id, string SourcePath, DateTime UsedAt, bool IsFinished);

    private static readonly JsonSerializerOptions _filmJson = new() { Converters = { new JsonStringEnumConverter() } };

    // Changed films wait here for the one task that writes them, so a drag does not wait for the database
    private readonly HashSet<string> _unsaved = [];
    private bool _isSaving;

    // Held while crops are written and while "Delete my data" deletes the rows, so that a crop is never written after them
    private readonly SemaphoreSlim _writing = new(1, 1);

    private const int MostSaveTries = 5;
    private static readonly TimeSpan BetweenSaveTries = TimeSpan.FromSeconds(5);

    // Where the platform keeps the lists of videos from before they were rows (Ikon.App's StorageStatePersistence). In the database
    // each is a row with the scope key "<app hash>:<hash of the session identity>:user:<user id>" and the list's stable id. As files
    // each is at reactive-storage/user/<app hash>/<hash of the session identity>/<user id>/<stable id>, in its user's own part of the
    // app's files, which can be listed only with that user's id. The app hash is the first 16 hex digits of the SHA-256 of the app
    // class's full name, and the stable id those of "explicit:" and the key the list was declared with
    private const string StateTable = "ikon_reactive_storage";
    private static readonly string AppHash = Hash16(typeof(ReframeApp).FullName ?? nameof(ReframeApp));
    private static readonly string ListStableId = Hash16("explicit:videos");

    private static string Hash16(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

    private static string ExportPathOf(string userId, string filmId) => $"users/{userId}/exports/{filmId}.mp4";

    private async Task<DbConnection> ConnectAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await ConnectAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS reframe_video (
                user_id text NOT NULL, id text NOT NULL, source_path text NOT NULL, film jsonb,
                added_at timestamptz NOT NULL DEFAULT now(), used_at timestamptz NOT NULL DEFAULT now(), PRIMARY KEY (user_id, id));
            CREATE TABLE IF NOT EXISTS reframe_sweep (name text PRIMARY KEY, first_at timestamptz NOT NULL);
            CREATE TABLE IF NOT EXISTS reframe_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            """);
    }

    /// <summary>The person's videos, newest first. Opening the app counts as using them all.</summary>
    private async Task<IReadOnlyList<Film>> LoadFilmsAsync(string userId)
    {
        await using var db = await ConnectAsync();
        await db.ExecuteAsync("UPDATE reframe_video SET used_at = now() WHERE user_id = @userId", new { userId });
        var films = await db.QueryAsync<string>("SELECT film::text FROM reframe_video WHERE user_id = @userId AND film IS NOT NULL ORDER BY added_at DESC", new { userId });
        return [.. films.Select(film => JsonSerializer.Deserialize<Film>(film, _filmJson)!)];
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    private async Task<string?> WhyNotAsync(Costly what)
    {
        await using var db = await ConnectAsync();
        int used = await db.QueryFirstAsync<int>("""
            INSERT INTO reframe_used (user_id, day, what, used) VALUES (@UserId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = reframe_used.used + 1 RETURNING used
            """, new { UserId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
        return Limits.WhyNot(what, used);
    }

    private async Task<int> CountKeptAsync()
    {
        await using var db = await ConnectAsync();
        return (int)await db.QueryFirstAsync<long>("SELECT count(*) FROM reframe_video WHERE user_id = @UserId AND film IS NOT NULL AND id <> @Id", new { UserId, SampleFilm.Id });
    }

    /// <summary>Notes an upload before its bytes arrive, so that the file is still found and deleted when the page closes during the upload.</summary>
    private async Task AddUploadAsync(string id, string sourcePath)
    {
        await using var db = await ConnectAsync();
        await db.ExecuteAsync("INSERT INTO reframe_video (user_id, id, source_path) VALUES (@UserId, @id, @sourcePath)", new { UserId, id, sourcePath });
    }

    /// <returns>The id of the upload that was noted for this file, or null when it was deleted meanwhile.</returns>
    private async Task<string?> FindUploadAsync(string sourcePath)
    {
        await using var db = await ConnectAsync();
        return await db.QueryFirstOrDefaultAsync<string>("SELECT id FROM reframe_video WHERE user_id = @UserId AND source_path = @sourcePath AND film IS NULL", new { UserId, sourcePath });
    }

    private void SaveSoon(string filmId)
    {
        lock (_unsaved)
        {
            _unsaved.Add(filmId);

            if (_isSaving)
            {
                return;
            }

            _isSaving = true;
        }

        _ = Task.Run(SaveUnsavedAsync);
    }

    private async Task SaveUnsavedAsync()
    {
        var failures = 0;

        while (true)
        {
            if (await SaveUnsavedNowAsync() is not { } isSaved)
            {
                lock (_unsaved)
                {
                    // A change that arrived just now starts a task of its own once this one has said it is done
                    if (_unsaved.Count == 0)
                    {
                        _isSaving = false;
                        return;
                    }
                }

                continue;
            }

            if (isSaved)
            {
                failures = 0;
                continue;
            }

            if (++failures >= MostSaveTries)
            {
                // The crops wait in _unsaved. The next change, or the instance when it stops, writes them
                lock (_unsaved)
                {
                    _isSaving = false;
                }

                return;
            }

            await Task.Delay(BetweenSaveTries);
        }
    }

    /// <summary>Writes the crops that wait to be written. Those of a save that fails wait again.</summary>
    /// <returns>Null when nothing waited, true when it was written, false when it failed.</returns>
    private async Task<bool?> SaveUnsavedNowAsync()
    {
        await _writing.WaitAsync();
        string[] ids = [];

        try
        {
            lock (_unsaved)
            {
                ids = [.. _unsaved];
                _unsaved.Clear();
            }

            if (ids.Length == 0)
            {
                return null;
            }

            await using var db = await ConnectAsync();

            foreach (var film in ids.Select(FilmOf).OfType<Film>())
            {
                await SaveAsync(db, UserId, film);
            }

            return true;
        }
        catch (Exception ex)
        {
            lock (_unsaved)
            {
                _unsaved.UnionWith(ids);
            }

            // The crops are still in memory and wait to be written again
            Log.Instance.Warning($"Reframe could not save the crops of films {string.Join(", ", ids)}: {ex.GetType().Name}");
            return false;
        }
        finally
        {
            _writing.Release();
        }
    }

    private async Task<bool> HasRowAsync(string filmId)
    {
        await using var db = await ConnectAsync();
        return await db.QueryFirstOrDefaultAsync<int?>("SELECT 1 FROM reframe_video WHERE user_id = @UserId AND id = @filmId", new { UserId, filmId }) != null;
    }

    // Only the sample gets a row from a save. A person's video has one from its upload, so a save that
    // arrives after the video was deleted writes nothing
    private static Task SaveAsync(DbConnection db, string userId, Film film) => db.ExecuteAsync(film.IsSample
        ? """
          INSERT INTO reframe_video (user_id, id, source_path, film) VALUES (@userId, @Id, @SourcePath, @json::jsonb)
          ON CONFLICT (user_id, id) DO UPDATE SET film = @json::jsonb
          """
        : "UPDATE reframe_video SET film = @json::jsonb WHERE user_id = @userId AND id = @Id",
        new { userId, film.Id, film.SourcePath, json = JsonSerializer.Serialize(film, _filmJson) });

    /// <summary>Deletes a file that arrived for a video that is no longer wanted.</summary>
    private Task DeleteStrayAsync(string path) => app.Files.Private.DeleteAsync(path, permanently: true);

    /// <summary>Deletes a video's files and then its row, so a file is never left with nothing pointing at it.</summary>
    private async Task DeleteStoredAsync(string userId, string filmId, string sourcePath)
    {
        if (sourcePath.StartsWith($"users/{userId}/", StringComparison.Ordinal))
        {
            await app.Files.Private.DeleteAsync(sourcePath, permanently: true);
        }

        await app.Files.Private.DeleteAsync(ExportPathOf(userId, filmId), permanently: true);
        await using var db = await ConnectAsync();
        await db.ExecuteAsync("DELETE FROM reframe_video WHERE user_id = @userId AND id = @filmId", new { userId, filmId });
    }

    /// <summary>Deletes every video, export and crop of a person.</summary>
    /// <param name="withCounts">False keeps today's counts, so that deleting does not begin the day again.</param>
    private async Task EraseAsync(string userId, bool withCounts)
    {
        await app.Files.Private.DeleteFolderAsync($"users/{userId}", permanently: true);
        await using var db = await ConnectAsync();
        await db.ExecuteAsync("DELETE FROM reframe_video WHERE user_id = @userId", new { userId });

        // Once more: an upload that finished between the two steps above has left a file that no row points at any more
        await app.Files.Private.DeleteFolderAsync($"users/{userId}", permanently: true);

        if (withCounts)
        {
            await db.ExecuteAsync("DELETE FROM reframe_used WHERE user_id = @userId", new { userId });
        }
    }

    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => EraseAsync(args.UserId, withCounts: true);

    /// <summary>Deletes the videos that their owners have not opened for 90 days, and uploads that never arrived.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        List<VideoRow> rows;

        await using (var db = await ConnectAsync())
        {
            await db.ExecuteAsync("DELETE FROM reframe_used WHERE day < current_date - 1");
            rows = [.. await db.QueryAsync<VideoRow>("""
                SELECT user_id AS UserId, id AS Id, source_path AS SourcePath, CASE WHEN film IS NULL THEN added_at ELSE used_at END AS UsedAt, film IS NOT NULL AS IsFinished
                FROM reframe_video WHERE film IS NULL OR used_at < now() - interval '1 day'
                """)];
        }

        var left = rows.Where(row => Limits.IsLeft(row.UsedAt, row.IsFinished, DateTime.UtcNow)).ToList();

        foreach (var row in left)
        {
            await DeleteStoredAsync(row.UserId, row.Id, row.SourcePath);
        }

        if (left.Count > 0)
        {
            Log.Instance.Info($"Reframe deleted {left.Count} videos whose owners have not opened the app for {Limits.DaysKept} days or that never arrived");
        }

        // Videos from before videos had rows get their rows when their owner next comes. Until everybody has had 90 days for that,
        // a file without a row may be one of theirs, so nothing without a row is deleted
        if (!Limits.MaySweepStrays(await FirstSweepAtAsync(), DateTime.UtcNow))
        {
            return;
        }

        var strays = await DeleteStraysAsync();
        var lists = await DeleteOldListsAsync(Limits.OwnersOf(strays));

        if (strays.Count + lists > 0)
        {
            Log.Instance.Info($"Reframe deleted {strays.Count} files that no video pointed at and {lists} lists of videos from before videos had rows, all older than {Limits.DaysKept} days");
        }
    }

    /// <returns>When the clean-up first ran with the rule for files without a row. The first run writes it.</returns>
    private async Task<DateTime> FirstSweepAtAsync()
    {
        await using var db = await ConnectAsync();
        return await db.QueryFirstAsync<DateTime>("""
            INSERT INTO reframe_sweep (name, first_at) VALUES ('strays', now()) ON CONFLICT (name) DO UPDATE SET first_at = reframe_sweep.first_at
            RETURNING first_at
            """);
    }

    /// <summary>Deletes the files under users/ that no row points at, of people whose newest file is older than 90 days.</summary>
    private async Task<IReadOnlyList<string>> DeleteStraysAsync()
    {
        var files = new List<(string Path, DateTimeOffset? At)>();

        await foreach (var file in app.Files.Private.EnumerateAsync("users"))
        {
            if (!file.IsShipped)
            {
                files.Add((file.Path, file.LastModified));
            }
        }

        HashSet<string> pointedAt;

        // Read after the files, so that a video that arrives meanwhile has its row already
        await using (var db = await ConnectAsync())
        {
            var rows = await db.QueryAsync<VideoRow>("SELECT user_id AS UserId, id AS Id, source_path AS SourcePath, used_at AS UsedAt, film IS NOT NULL AS IsFinished FROM reframe_video");
            pointedAt = [.. rows.SelectMany(row => new[] { row.SourcePath, ExportPathOf(row.UserId, row.Id) })];
        }

        var strays = Limits.Strays(files, pointedAt, DateTimeOffset.UtcNow);

        foreach (var path in strays)
        {
            await app.Files.Private.DeleteAsync(path, permanently: true);
        }

        return strays;
    }

    /// <summary>
    /// Deletes the lists of videos from before videos had rows, of people who never came back. The rows are found by the app's scope
    /// key. A file can be listed only with its user's id, so the files looked at are those of the people whose videos were just deleted.
    /// </summary>
    /// <param name="owners">The user ids of the people whose files without a row were deleted.</param>
    private async Task<int> DeleteOldListsAsync(IReadOnlyList<string> owners)
    {
        var count = 0;

        await using (var db = await ConnectAsync())
        {
            try
            {
                count = await db.ExecuteAsync($"DELETE FROM {StateTable} WHERE updated_at < now() - @kept AND scope_key LIKE @scope AND stable_id = @id",
                    new { kept = TimeSpan.FromDays(Limits.DaysKept), scope = $"{AppHash}:%:user:%", id = ListStableId });
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // The platform keeps these values as files, which are deleted below
            }
        }

        var spaceId = app.Files.Private.GetAssetUri("users").SpaceId;

        foreach (var owner in owners)
        {
            var files = new Dictionary<string, AssetListingEntry>();

            await foreach (var file in Asset.Instance.EnumerateAsync(new AssetQuery(new AssetUri(AssetClass.CloudFilePrivate, $"reactive-storage/user/{AppHash}/", spaceId, owner))))
            {
                files[file.AssetUri.Path] = file;
            }

            foreach (var path in Limits.OldLists(files.Select(f => (f.Key, f.Value.Metadata.LastModified)), ListStableId, DateTimeOffset.UtcNow))
            {
                await Asset.Instance.DeleteAsync(files[path].AssetUri, permanently: true);
                count++;
            }
        }

        return count;
    }
}
