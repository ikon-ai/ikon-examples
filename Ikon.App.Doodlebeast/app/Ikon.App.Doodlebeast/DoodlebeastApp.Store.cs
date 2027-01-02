// What the app keeps in its database:
//   doodlebeast_used   how much one person has used on a day of what costs money. Whose: that person's.
// Everything else is files, which Shelf knows: the creatures, their pictures and who lives in a meadow.

/// <summary>Opens, keeps and deletes. <see cref="Shelf"/> knows where everything is.</summary>
public partial class DoodlebeastApp
{
    // When the database is slow, a page waits at most this long
    private static readonly TimeSpan LongestCount = TimeSpan.FromSeconds(4);

    private readonly Shelf _shelf = new(new Tree(app.Files.Private), new Tree(app.Files.Public), TimeProvider.System);

    private sealed record UsedRow(string What, int Used);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        try
        {
            await using var db = await OpenAsync();
            await db.ExecuteAsync("CREATE TABLE IF NOT EXISTS doodlebeast_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what))");
        }
        catch (Exception e)
        {
            // The meadow opens all the same. Without the table nothing can be counted, and what can't be counted is refused
            Log.Instance.Error($"The table of the day's counts could not be made: {NameOf(e)}");
        }
    }

    /// <summary>Counts one more, unless the day's limit is used up. One statement, so two meadows can't both get the last one.</summary>
    /// <returns>The day's count with this one, or null when the limit was used up already and nothing was counted.</returns>
    private async Task<int?> CountAsync(string userId, Costly what)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<int?>("""
            INSERT INTO doodlebeast_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = doodlebeast_used.used + 1 WHERE doodlebeast_used.used < @most
            RETURNING used
            """, new { userId, day = Today, what = what.ToString(), most = Allowance.Most(what) });
    }

    private async Task ArriveAsync(string userId, int client)
    {
        await MoveOldStateAsync(userId);
        await LoadUsedAsync(userId, client);
    }

    /// <summary>
    /// Moves what an earlier version stored for a person into the table, and deletes the stored value. Today's counts are moved, so that the change lifts no limit.
    /// The stored album is only deleted: the album is read from the creatures' files. The app can't reach the stored values of people who don't come, so those stay until
    /// their account is deleted.
    /// </summary>
    private async Task MoveOldStateAsync(string userId)
    {
        try
        {
            if (_used.ValueFor(userId) is { } old)
            {
                if (old.Day == Today.DayNumber)
                {
                    await using var db = await OpenAsync().WaitAsync(LongestCount);

                    foreach (var (what, used) in new[] { (Costly.Beasts, old.Beasts), (Costly.Talks, old.Talks), (Costly.Names, old.Names), (Costly.Presses, old.Presses) }.Where(c => c.Item2 > 0))
                    {
                        await db.ExecuteAsync("""
                            INSERT INTO doodlebeast_used (user_id, day, what, used) VALUES (@userId, @day, @what, @used)
                            ON CONFLICT (user_id, day, what) DO UPDATE SET used = greatest(doodlebeast_used.used, excluded.used)
                            """, new { userId, day = Today, what = what.ToString(), used });
                    }
                }

                _used.ClearFor(userId);
            }

            if (_mine.ValueFor(userId).All.Count > 0)
            {
                _mine.ClearFor(userId);
            }
        }
        catch (Exception e)
        {
            // Tried again the next time the person comes. Until then the old value is kept and nothing reads it
            Log.Instance.Warning($"What an earlier version stored for user {userId} could not be moved: {NameOf(e)}");
        }
    }

    /// <summary>Reads what a person has used today, so that their page can say what is used up before they try.</summary>
    private async Task LoadUsedAsync(string userId, int client)
    {
        try
        {
            await using var db = await OpenAsync().WaitAsync(LongestCount);
            var today = Today;
            var used = new Allowance(today);

            foreach (var row in await db.QueryAsync<UsedRow>("SELECT what AS What, used AS Used FROM doodlebeast_used WHERE user_id = @userId AND day = @today", new { userId, today }))
            {
                used = Enum.TryParse<Costly>(row.What, out var kind) ? used.With(kind, row.Used) : used;
            }

            // What the page counted while this was read is in its copy already, and a count never goes down
            var known = UsedOf(client);
            _today.SetFor(client, Enum.GetValues<Costly>().Aggregate(used, (sum, kind) => sum.With(kind, known.Of(kind))));
        }
        catch (Exception e)
        {
            // The page then offers what may be used up, and the database refuses it when it is tried
            Log.Instance.Warning($"What user {userId} has used today could not be read: {NameOf(e)}");
        }
    }

    /// <summary>Deletes the counts of days that are over.</summary>
    /// <returns>How many rows went.</returns>
    private async Task<int> ForgetOldCountsAsync()
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("DELETE FROM doodlebeast_used WHERE day < @yesterday", new { yesterday = Today.AddDays(-1) });
    }

    private sealed class Tree(AppFileTree files) : ITree
    {
        public async Task<string?> ReadAsync(string path)
        {
            try
            {
                return await files.ReadTextAsync(path);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }

        // The earlier content of a file that is overwritten is not worth keeping, and a temporary file's is deleted at once
        public Task WriteAsync(string path, string text) => files.WriteTextAsync(path, text, new AppFileWriteOptions { MimeType = "application/json", IsTemporary = true });

        public Task WriteAsync(string path, byte[] bytes, string type) => files.WriteBytesAsync(path, bytes, type);

        public Task DeleteAsync(string path) => files.DeleteAsync(path, permanently: true);

        public Task DeleteFolderAsync(string folder) => files.DeleteFolderAsync(folder, permanently: true);

        public async Task<IReadOnlyList<Entry>> ListAsync(string folder) => [.. (await files.ListAsync(folder)).Where(f => !f.IsShipped).Select(f => new Entry(f.Path, f.LastModified ?? DateTimeOffset.UtcNow))];
    }

    private static bool IsBeastId(string id) => id.Length == 24 && id.All(char.IsAsciiHexDigitLower);

    private bool IsExample(string id) => _examples.Any(e => e.Id == id);

    /// <summary>The creatures that come with the app and walk about in a meadow nobody has drawn in yet. scripts/keep-example.py makes one from a creature made in the app.</summary>
    private async Task<IReadOnlyList<Beast>> ReadExamplesAsync()
    {
        var files = (await app.Files.Private.ListAsync("examples")).Where(f => f.IsShipped && f.Path.EndsWith(".json", StringComparison.Ordinal)).OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        var beasts = (await Task.WhenAll(files.Select(f => app.Files.Private.ReadTextAsync(f.Path)))).Select(text => JsonSerializer.Deserialize<Beast>(text)!).ToList();
        return [.. await Task.WhenAll(beasts.Select(b => WithUrlAsync(b with { Owner = "" })))];
    }

    /// <summary>A creature with the address of its picture, which only the files know.</summary>
    private async Task<Beast> WithUrlAsync(Beast beast) =>
        beast with { Url = await app.Files.Public.GetUrlAsync(beast.Picture), PartsUrl = beast.Parts is { Length: > 0 } parts ? await app.Files.Public.GetUrlAsync(parts) : "" };

    /// <summary>Lets in who lives here: the creatures of the meadow's list, or the examples while it has none.</summary>
    private async Task OpenMeadowAsync(string room)
    {
        await _opening.WaitAsync();

        try
        {
            if (_isLoaded.Value)
            {
                return;
            }

            // A restart of the run keeps what the page was shown, and the meadow itself starts empty
            _beasts.Value = [];
            // A name that its maker typed in another meadow stays there
            var living = await _shelf.ReadMeadowAsync(room, _examples) is { } kept ? await Task.WhenAll(kept.Select(b => IsExample(b.Id) ? Task.FromResult(b) : WithUrlAsync(b.In(Here)))) : null;

            foreach (var beast in living ?? _examples)
            {
                Enter(beast, isNew: false);
            }

            _isLoaded.Value = true;

            if (living != null)
            {
                MarkUsedAsync(room, living).ObserveInBackground();
            }
        }
        catch (Exception e)
        {
            // The page says that the meadow can't be reached. The meadow is read again when a page joins, which "Try again" makes it do
            Log.Instance.Error($"A meadow could not be opened: {NameOf(e)}");
        }
        finally
        {
            _opening.Release();
        }
    }

    private async Task MarkUsedAsync(string room, IReadOnlyList<Beast> living)
    {
        try
        {
            await Task.WhenAll([_shelf.UsedAsync(room), .. living.Where(b => !IsExample(b.Id)).Select(b => _shelf.UsedAsync(b.Id))]);
        }
        catch (Exception e)
        {
            // Only the next opening within 90 days is needed to keep it
            Log.Instance.Warning($"A meadow's opening was not noted: {NameOf(e)}");
        }
    }

    /// <summary>Writes who lives in the meadow now. A list that can't be written is written with the next change, or within half a minute while somebody is in the meadow.</summary>
    private async Task SaveMeadowAsync()
    {
        if (Room is not { } room || !_isLoaded.Value)
        {
            return;
        }

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                _isSaveOwed = false;
                await _shelf.SaveMeadowAsync(room, () => [.. _beasts.Value.Select(b => b.Id)]);
                return;
            }
            catch (Exception e)
            {
                _isSaveOwed = true;
                Log.Instance.Warning($"Attempt {attempt} to save a meadow's list failed: {NameOf(e)}");
            }
        }
    }

    /// <summary>Opens the album with the newest creatures that the files say the person has drawn. The list on the page is only a copy, which two open pages could each have changed.</summary>
    private async Task OpenAlbumAsync()
    {
        _panel.Value = Panel.Album;
        var (client, me) = (ReactiveScope.ClientId, Me);

        try
        {
            var mine = await Task.WhenAll((await _shelf.MineAsync(me)).Take(MostMine).Select(ReadPageAsync));
            _album.SetFor(client, [.. mine.OfType<Beast>().OrderByDescending(b => b.MadeAt).Select(b => new Mine(b.Id, b.Nature.Name, b.Url))]);
        }
        catch (Exception e)
        {
            // The album shows what this page read before, or nothing
            Log.Instance.Warning($"An album could not be read from the files: {NameOf(e)}");
        }
    }

    /// <summary>Takes out of the meadow what its maker has deleted somewhere else.</summary>
    private async Task DropGoneAsync()
    {
        try
        {
            var gone = await _shelf.GoneOfAsync([.. _beasts.Value.Where(b => !IsExample(b.Id)).Select(b => b.Id)]);

            if (gone.Count(Leave) > 0)
            {
                await SaveMeadowAsync();
            }
        }
        catch (Exception e)
        {
            // Asked again in half a minute
            Log.Instance.Warning($"A meadow could not look for deleted creatures: {NameOf(e)}");
        }
    }

    /// <summary>A creature from the files, as its maker named it. Null when it is gone, and also when it couldn't be read.</summary>
    private async Task<Beast?> ReadPageAsync(string id)
    {
        try
        {
            return await ReadCreatureAsync(id);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Creature {Mark(id)} could not be read: {NameOf(e)}");
            return null;
        }
    }

    /// <returns>Null when there is no such creature.</returns>
    private async Task<Beast?> ReadCreatureAsync(string id)
    {
        if (_examples.FirstOrDefault(e => e.Id == id) is { } example)
        {
            return example;
        }

        if (!IsBeastId(id) || await _shelf.ReadAsync(id) is not { } beast)
        {
            return null;
        }

        // Only the next opening within 90 days is needed to keep it. The failure is logged by its kind: its own words hold the file's path, and so the creature's id
        _shelf.UsedAsync(id).ObserveInBackground(e => Log.Instance.Warning($"The opening of creature {Mark(id)} was not noted: {NameOf(e)}"));
        return await WithUrlAsync(beast);
    }

    private string? WhyNotBring(string id) =>
        Room == null ? NoMeadow
        : _beasts.Value.Any(b => b.Id == id) ? "It is here already."
        : _beasts.Value.Count >= Meadow.Most ? $"This meadow is full: {Meadow.Most} creatures live here. Send one home first."
        : null;

    /// <summary>Lets the creature of a link into this meadow, and tells the page when it can't come.</summary>
    private async Task BringAsync(string id, int client)
    {
        if (!_isLoaded.Value)
        {
            // The page says that the meadow can't be reached
            return;
        }

        if (_beasts.Value.Any(b => b.Id == id))
        {
            // It is here already, so the link only opens its card
            _chosen.SetFor(client, id);
            return;
        }

        try
        {
            if (WhyNotBring(id) is { } reason)
            {
                throw new UserException(reason);
            }

            await LetInAsync(await ReadToBringAsync(id) ?? throw new UserException(Gone), client);
        }
        catch (UserException refused)
        {
            _problem.SetFor(client, refused.Message);
        }
    }

    private async Task BringMineAsync(string id)
    {
        if (WhyNotBring(id) is { } reason)
        {
            throw new UserException(reason);
        }

        if (await ReadToBringAsync(id) is not { } beast)
        {
            // The album is the person's own list, and a creature in it that no longer exists is taken out. One that only couldn't be read stays
            _album.Value = [.. _album.Value.Where(m => m.Id != id)];
            throw new UserException(Gone);
        }

        await LetInAsync(beast, ReactiveScope.ClientId);
        _panel.Value = Panel.None;
    }

    /// <returns>Null when there is no such creature.</returns>
    /// <exception cref="UserException">It couldn't be read, which is another thing than a creature that is gone.</exception>
    private async Task<Beast?> ReadToBringAsync(string id)
    {
        try
        {
            return await ReadCreatureAsync(id);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Creature {Mark(id)} could not be read to bring it: {NameOf(e)}");
            throw new UserException("That creature can't be reached right now. Try again in a moment.");
        }
    }

    /// <summary>Lets a creature that exists into this meadow and opens its card.</summary>
    private async Task LetInAsync(Beast beast, int client)
    {
        // What comes in by a link or from the album brings no name that was typed somewhere else
        if (!Enter(beast.In(Here), isNew: true))
        {
            // The meadow filled up, or somebody else brought it, while it was read
            throw new UserException(WhyNotBring(beast.Id) ?? "It is here already.");
        }

        _chosen.SetFor(client, beast.Id);
        await SaveMeadowAsync();
    }

    /// <summary>Takes a creature out of this meadow. It stays in its maker's album and in other meadows.</summary>
    private async Task SendHomeAsync(string id)
    {
        if (Leave(id))
        {
            _chosen.Value = null;
            await SaveMeadowAsync();
        }
    }

    /// <summary>Deletes one of the person's creatures everywhere, with its picture.</summary>
    private async Task DeleteAsync(string id)
    {
        if (!IsBeastId(id) || !await _shelf.DeleteAsync(id, Me))
        {
            // Gone already, which is what was asked for. Somebody else's creature is never in the album
            _album.Value = [.. _album.Value.Where(m => m.Id != id)];
            return;
        }

        _album.Value = [.. _album.Value.Where(m => m.Id != id)];

        if (_chosen.Value == id)
        {
            _chosen.Value = null;
        }

        if (Leave(id))
        {
            await SaveMeadowAsync();
        }
    }

    /// <summary>
    /// Deletes everything the app knows about the person who presses. The person's counts stay, or deleting would lift the limits. The weekly cleaning deletes those of earlier days. A note of when the person deleted,
    /// under the person's hash, stays for one to two weeks, so that a creature that was being made then is not kept.
    /// </summary>
    private async Task DeleteMineAsync()
    {
        var (client, me) = (ReactiveScope.ClientId, Me);

        // A drawing on its way must not become a creature afterwards. KeepAsync refuses it too, by the mark EraseAsync leaves
        _making.SetFor(client, null);
        _album.Value = [];
        _keepsDrawing.SetFor(client, false);
        var gone = await _shelf.EraseAsync(me);

        if (gone.Count(Leave) + _beasts.Value.Where(b => b.Owner == me).Select(b => b.Id).ToList().Count(Leave) > 0)
        {
            await SaveMeadowAsync();
        }

        _chosen.SetFor(client, null);
        _nameDraft.SetFor(client, "");
        _panel.SetFor(client, Panel.None);
    }

    /// <summary>A person's counts are rows that IKON deletes itself (<see cref="PersonalDataAttribute"/>). Their creatures are files, which are deleted here.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal Task EraseUserDataAsync(UserDataErasureEventArgs args) => _shelf.EraseAsync(HashOf(args.UserId));

    [Scheduled(Weekly = "Monday 04:00", TimeZone = "UTC")]
    internal async Task ForgetOldAsync()
    {
        var (forgotten, failed) = await _shelf.ForgetOldAsync();

        if (forgotten > 0)
        {
            Log.Instance.Info($"{forgotten} creatures that nobody opened for {Shelf.Lifetime.Days} days were deleted");
        }

        if (failed > 0)
        {
            Log.Instance.Warning($"{failed} old creatures could not be read or deleted, and are tried again next week");
        }

        try
        {
            if (await ForgetOldCountsAsync() is > 0 and var count)
            {
                Log.Instance.Info($"{count} counts of earlier days were deleted");
            }
        }
        catch (Exception e)
        {
            // Tried again next week, and nothing of it is shown to anybody
            Log.Instance.Warning($"The counts of earlier days could not be deleted: {NameOf(e)}");
        }
    }
}
