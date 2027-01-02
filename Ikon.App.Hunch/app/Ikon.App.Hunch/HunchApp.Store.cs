using Npgsql;

/// <summary>
/// Where a person's files and boards are kept: in the app's private files, in a folder named by a hash of their id. A board is a small
/// file beside its file. Writing it also says that the file was used, which is what the daily clean-up reads.
/// </summary>
public partial class HunchApp
{
    // One at a time: a board is written only while its sheet is still there, so nothing that was deleted is written again
    private readonly SemaphoreSlim _keeping = new(1, 1);
    private readonly Dictionary<string, int> _writtenOn = [];
    private bool _isLoaded;

    // Raised by "Delete my data". A file that was on its way before it is not kept after it
    private int _deletions;

    // When this instance read the person's files. An account that is deleted after it is deleted in another instance
    private DateTimeOffset _loaded;

    // Where the platform keeps per-user values when it keeps them in the database (Ikon.App's StorageStatePersistence): one row for each
    // value, with the scope key "<app hash>:<hash of the session identity>:user:<user id>". The app hash is the first 16 hex digits of
    // the SHA-256 of the app class's full name. When the platform keeps them as files instead, each is in its user's own part of the
    // app's files, which can be listed only with that user's id. The app does not know the ids of people who never came back, so it
    // can't reach those files, and the platform deletes them with the account
    private const string StateTable = "ikon_reactive_storage";
    private static readonly string StateScope = $"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(typeof(HunchApp).FullName ?? nameof(HunchApp))))[..16]}:%:user:%";

    // IKON deletes the content of these files as soon as they are deleted or overwritten. It keeps the content of other files for 30 days
    private static readonly AppFileWriteOptions KeptNoLonger = new() { IsTemporary = true };

    private string BoardPath(string id) => $"{Folder}/{id}.json";

    private async Task LoadAsync()
    {
        await _keeping.WaitAsync();

        try
        {
            // The instance that runs the daily clean-up belongs to no person, so it has nothing to load
            if (_isLoaded || UserId.Length == 0)
            {
                return;
            }

            // Both values are read here, so that a press right after the start sees the person's earlier boards and what they have used today
            await _sheets.LoadForAsync(UserId);
            await _used.LoadForAsync(UserId);
            _loaded = DateTimeOffset.UtcNow;
            var files = await app.Files.Private.ListAsync(Folder);
            var sheets = new List<Sheet>();

            foreach (var board in files.Where(f => f.Path.EndsWith(".json", StringComparison.Ordinal)).OrderBy(f => f.LastModified))
            {
                if (Read(await app.Files.Private.ReadTextAsync(board.Path)) is { } sheet && (IsSample(sheet.Id) || files.Any(f => f.Path == sheet.Path)))
                {
                    sheets.Add(sheet);
                }
                else
                {
                    await app.Files.Private.DeleteAsync(board.Path, permanently: true);
                }
            }

            foreach (var before in Sheets.ToMove(_sheets.ValueFor(UserId), sheets, files.Select(f => f.Path).ToHashSet(), IsSample))
            {
                await WriteAsync(before);
                sheets.Add(before);
            }

            if (_sheets.ValueFor(UserId).Count > 0)
            {
                _sheets.SetFor(UserId, []);
            }

            _mine.Value = sheets;
            _isLoaded = true;
        }
        finally
        {
            _keeping.Release();
        }
    }

    private static Sheet? Read(string board)
    {
        try
        {
            return JsonSerializer.Deserialize<Sheet>(board);
        }
        catch (JsonException)
        {
            // A board that can't be read is treated as one that isn't there: LoadAsync deletes it, and its file goes unused
            return null;
        }
    }

    private async Task WriteAsync(Sheet sheet)
    {
        await app.Files.Private.WriteTextAsync(BoardPath(sheet.Id), JsonSerializer.Serialize(sheet), KeptNoLonger with { MimeType = "application/json" });
        _writtenOn[sheet.Id] = Today;

        // Read only now that the board is written. The deletion of an account leaves its time first and deletes after, so one that ran
        // meanwhile either took this board or is seen here
        if (Sheets.IsErasedSince(await ErasedAtAsync(UserId), _loaded))
        {
            _mine.Value = [];
            _loaded = DateTimeOffset.UtcNow;
            await app.Files.Private.DeleteFolderAsync(Folder, permanently: true);
        }
    }

    /// <summary>Keeps a file that has just arrived, with an empty board.</summary>
    /// <param name="deletions">What <see cref="_deletions"/> was when the file began to arrive.</param>
    /// <returns>False when the person has deleted their data since, and the file is not kept.</returns>
    private async Task<bool> AddAsync(Sheet sheet, byte[] bytes, int deletions)
    {
        await _keeping.WaitAsync();

        try
        {
            if (deletions != _deletions)
            {
                return false;
            }

            await app.Files.Private.WriteBytesAsync(sheet.Path, bytes, KeptNoLonger);
            _mine.Value = Sheets.Keep(_mine.Value, sheet, mayAdd: true);
            await WriteAsync(sheet);
            return true;
        }
        finally
        {
            _keeping.Release();
        }
    }

    /// <summary>Keeps the file's new board, and draws it in every window that shows it. A file that was deleted meanwhile stays deleted.</summary>
    /// <param name="stopped">Cancelled when the person has deleted everything since the change began.</param>
    private async Task KeepAsync(Sheet sheet, CancellationToken stopped = default)
    {
        await _keeping.WaitAsync(CancellationToken.None);

        try
        {
            stopped.ThrowIfCancellationRequested();
            var kept = Sheets.Keep(_mine.Value, sheet, IsSample(sheet.Id));

            if (ReferenceEquals(kept, _mine.Value))
            {
                return;
            }

            _mine.Value = kept;
            await WriteAsync(sheet);
        }
        finally
        {
            _keeping.Release();
        }

        foreach (var client in app.Clients.Ids.Where(c => _open.ValueFor(c) == sheet.Id).ToList())
        {
            await DrawAsync(client, sheet, _picks.ValueFor(client));
        }
    }

    /// <summary>Says that the file is in use, by writing its board again on the first opening of a day.</summary>
    private async Task TouchAsync(string id)
    {
        await _keeping.WaitAsync();

        try
        {
            if (_writtenOn.GetValueOrDefault(id) != Today && _mine.Value.FirstOrDefault(s => s.Id == id) is { } sheet)
            {
                await WriteAsync(sheet);
            }
        }
        finally
        {
            _keeping.Release();
        }
    }

    private async Task DeleteAsync(string id)
    {
        if (_busy.ContainsKey(id))
        {
            throw new HunchException("Hunch is still working on this file. Delete it when it is done.");
        }

        await _keeping.WaitAsync();

        try
        {
            if (_mine.Value.FirstOrDefault(s => s.Id == id) is not { } sheet)
            {
                return;
            }

            // The file first and the list last: when a step fails, the file is still in the list and can be deleted again
            if (!IsSample(id))
            {
                try
                {
                    await app.Files.Private.DeleteAsync(sheet.Path, permanently: true);
                }
                catch (FileNotFoundException)
                {
                    // An earlier try deleted the file and failed at the board, which is deleted now
                }
            }

            await app.Files.Private.DeleteAsync(BoardPath(id), permanently: true);
            _mine.Value = [.. _mine.Value.Where(s => s.Id != id)];
        }
        finally
        {
            _keeping.Release();
        }

        await CloseAsync(id);
    }

    /// <summary>Lets go of the rows in memory, and shows another file in the windows that showed this one.</summary>
    private async Task CloseAsync(string id)
    {
        await _opening.WaitAsync();

        try
        {
            if (_books.Remove(id, out var book))
            {
                book.Dispose();
            }
        }
        finally
        {
            _opening.Release();
        }

        foreach (var client in app.Clients.Ids.Where(c => _open.ValueFor(c) == id).ToList())
        {
            await OpenAsync(client, _mine.Value.LastOrDefault(s => !IsSample(s.Id))?.Id ?? Samples.All[0].Id);
        }
    }

    /// <summary>
    /// "Delete my data": every file and board of the person who presses, at once and for good. A question that is running is stopped
    /// first. Today's count of answers stays, or deleting would lift the limit.
    /// </summary>
    private async Task DeleteMineAsync()
    {
        _stop.Cancel();
        await _analysis;
        await _keeping.WaitAsync();
        IReadOnlyList<Sheet> gone;

        try
        {
            _deletions++;
            gone = _mine.Value;
            _mine.Value = [];
            _sheets.SetFor(UserId, []);
            await ForgetAsync(UserId);
        }
        finally
        {
            _keeping.Release();
        }

        foreach (var sheet in gone)
        {
            await CloseAsync(sheet.Id);
        }
    }

    private Task ForgetAsync(string userId) => app.Files.Private.DeleteFolderAsync(FolderOf(userId), permanently: true);

    /// <summary>
    /// Runs when an account is deleted, in an instance that is nobody's. The count of answers and what is left of earlier boards are
    /// the person's own state, which IKON deletes itself. The files are not. The time is left first, so that the person's own instance,
    /// if one is running, keeps nothing that it writes after this.
    /// </summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args)
    {
        await using (var db = await app.DatabaseAsync())
        {
            await db.OpenAsync();
            await db.ExecuteAsync("""
                CREATE TABLE IF NOT EXISTS hunch_erased (who text PRIMARY KEY, at timestamptz NOT NULL);
                INSERT INTO hunch_erased (who, at) VALUES (@who, now()) ON CONFLICT (who) DO UPDATE SET at = excluded.at;
                """, new { who = Who(args.UserId) });
        }

        await ForgetAsync(args.UserId);
    }

    // hunch_erased holds when an account was deleted, for a day. The time outlives the account, so it is kept under a hash and not the user id
    private static string Who(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"hunch-erased:{userId}")));

    /// <returns>When the person's account was deleted, or null.</returns>
    private async Task<DateTimeOffset?> ErasedAtAsync(string userId)
    {
        await using var db = await app.DatabaseAsync();
        await db.OpenAsync();

        try
        {
            var seconds = await db.ExecuteScalarAsync<double?>("SELECT extract(epoch FROM at)::float8 FROM hunch_erased WHERE who = @who", new { who = Who(userId) });

            // Rounded up, so that what was read in the same millisecond as the deletion is not kept
            return seconds is { } s ? DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Ceiling(s * 1000)) : null;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            // No account was ever deleted
            return null;
        }
    }

    /// <summary>
    /// Deletes the stored state of people who have not come for 90 days: their day's counts, and the boards from before boards were
    /// files, which nothing else would delete when their person never returns. It reaches them when the platform keeps them as rows.
    /// </summary>
    /// <returns>How many rows.</returns>
    private async Task<int> ForgetUnusedStateAsync(DateTimeOffset now)
    {
        var count = 0;

        await using (var db = await app.DatabaseAsync())
        {
            await db.OpenAsync();

            try
            {
                await db.ExecuteAsync("DELETE FROM hunch_erased WHERE at < @since", new { since = now - TimeSpan.FromDays(1) });
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // No account was ever deleted
            }

            try
            {
                // The app keeps nothing else for one person there
                count = await db.ExecuteAsync($"""
                    DELETE FROM {StateTable} old WHERE old.scope_key LIKE @scope
                    AND NOT EXISTS (SELECT 1 FROM {StateTable} newer WHERE newer.scope_key = old.scope_key AND newer.updated_at > @since)
                    """, new { since = now - Expiry.Kept, scope = StateScope });
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // The platform keeps these values as files, which the app can't list for people who never came back
            }
        }

        return count;
    }

    /// <summary>Deletes for good the files and boards that nobody has opened for 90 days, and what a deletion left to be restored.</summary>
    [Scheduled(Daily = "03:50", TimeZone = "UTC")]
    internal async Task CleanUpAsync()
    {
        var files = new List<(string Path, DateTimeOffset At)>();

        await foreach (var file in app.Files.Private.EnumerateAsync("files"))
        {
            if (!file.IsShipped && file.LastModified is { } at)
            {
                files.Add((file.Path, at));
            }
        }

        var unused = Expiry.Unused(files, DateTimeOffset.UtcNow);

        foreach (var path in unused)
        {
            await app.Files.Private.DeleteAsync(path, permanently: true);
        }

        // A file that was deleted without "permanently" can be restored for 30 days by anybody who can edit the app, and can't be
        // deleted for good while it waits there. So it is brought back and deleted again
        var waiting = new List<DeletedAppFile>();
        var left = 0;

        try
        {
            await foreach (var deleted in app.Files.Private.EnumerateDeletedAsync("files"))
            {
                waiting.Add(deleted);
            }
        }
        catch (NotSupportedException)
        {
            // An app that keeps its files on its own disk keeps nothing after a delete, so nothing waits
        }

        foreach (var deleted in waiting)
        {
            try
            {
                await app.Files.Private.RestoreAsync(deleted.Path, deleted.Id);
                await app.Files.Private.DeleteAsync(deleted.Path, permanently: true);
            }
            catch (Exception e) when (e is InvalidOperationException or FileNotFoundException)
            {
                // If this file can't be restored at all, nobody else can restore it either. If only this attempt failed, the next night tries again. IKON deletes the file for good after 30 days at the latest
                left++;
            }
        }

        if (left > 0)
        {
            Log.Instance.Warning($"The daily clean-up could not delete {left} deleted files for good. They stay restorable for up to 30 days");
        }

        var state = await ForgetUnusedStateAsync(DateTimeOffset.UtcNow);

        if (unused.Count + waiting.Count - left + state > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {unused.Count} files and boards that nobody opened for {Expiry.Kept.Days} days, {state} stored values of people who did not come for as long, and {waiting.Count - left} deleted files that could still be restored");
        }
    }
}
