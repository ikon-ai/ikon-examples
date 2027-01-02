// A walk is kept, so that its link still opens the list when the instance has stopped. A fault is written as soon as it is found.
//
//   snag_walk   one row for each walk. Whose: user_id, the person who began it. helpers has the user ids of that person's other devices.
//   snag_item   the faults of a walk, each with the close-up that is kept of it. Whose: the walk's owner. Deleted with the walk.
//   snag_check  what a check said of a text of a walk, under a hash of the text. Whose: the walk's owner. Deleted with the walk.
//   snag_use    how much one person used on a day. Whose: that person. "Delete my data" keeps it, or deleting would give a new day.
public partial class SnagApp
{
    private const int EarlierShown = 30;
    private const int LongestSide = 900;
    private static readonly JsonSerializerOptions StoreJson = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>
    /// A picture. While somebody films, the newest whole still and the one from when the person began to talk are held in memory in one of these.
    /// What is kept of a fault, in memory and in the store, is only its close-up.
    /// </summary>
    private sealed record Shot(byte[] Data, int Width, int Height);

    public sealed record EarlierWalk(string Room, string Brief, DateTime At, long Snags);

    private sealed record WalkRow(string UserId, string Brief, string Key, string Summary, DateTime At, bool Shared, bool Sample, string[] Helpers);

    private sealed record OldRow(string Room, string Item, byte[]? Picture);

    /// <param name="WasLookedAt">False when the check of the close-up did not run.</param>
    private sealed record Old(Snag Snag, Shot? Shot, bool WasLookedAt);

    private sealed record CheckRow(string Key, bool IsFit);

    private sealed record ItemRow(int Number, string Item, byte[]? Picture, int Width, int Height, bool Cut);

    /// <summary>Who may do what in this walk. Not a reactive, because the key lets its holder film.</summary>
    private sealed record Holder(string UserId, string Key, IReadOnlyList<string> Helpers, bool IsSample);

    private readonly ConcurrentDictionary<int, Shot> _shots = new();
    private readonly SemaphoreSlim _saving = new(1, 1);
    private readonly Reactive<bool> _notSaved = new(false);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTablesAsync()
    {
        await using var db = await OpenAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS snag_walk (
                room text PRIMARY KEY, user_id text NOT NULL, brief text NOT NULL, key text NOT NULL, summary text NOT NULL DEFAULT '', at timestamptz NOT NULL);
            CREATE INDEX IF NOT EXISTS snag_walk_user ON snag_walk (user_id, at DESC);
            ALTER TABLE snag_walk ADD COLUMN IF NOT EXISTS opened timestamptz NOT NULL DEFAULT now();
            ALTER TABLE snag_walk ADD COLUMN IF NOT EXISTS shared boolean NOT NULL DEFAULT false;
            ALTER TABLE snag_walk ADD COLUMN IF NOT EXISTS sample boolean NOT NULL DEFAULT false;
            ALTER TABLE snag_walk ADD COLUMN IF NOT EXISTS helpers text[] NOT NULL DEFAULT '{}';
            CREATE TABLE IF NOT EXISTS snag_item (
                room text NOT NULL REFERENCES snag_walk (room) ON DELETE CASCADE, number integer NOT NULL, item jsonb NOT NULL,
                picture bytea, width integer NOT NULL, height integer NOT NULL, PRIMARY KEY (room, number));
            ALTER TABLE snag_item ADD COLUMN IF NOT EXISTS cut boolean NOT NULL DEFAULT false;
            CREATE TABLE IF NOT EXISTS snag_check (
                room text NOT NULL REFERENCES snag_walk (room) ON DELETE CASCADE, text_key text NOT NULL, fit boolean NOT NULL, PRIMARY KEY (room, text_key));
            CREATE TABLE IF NOT EXISTS snag_use (user_id text NOT NULL, day date NOT NULL, kind text NOT NULL, count int NOT NULL, PRIMARY KEY (user_id, day, kind));
            """);
    }

    private async Task LoadAsync()
    {
        await using var db = await OpenAsync();
        var row = await db.QueryFirstOrDefaultAsync<WalkRow>("""
            UPDATE snag_walk SET opened = now() WHERE room = @Room
            RETURNING user_id AS UserId, brief AS Brief, key AS Key, summary AS Summary, at AS At, shared AS Shared, sample AS Sample, helpers AS Helpers
            """, new { Room });

        if (row == null)
        {
            return;
        }

        var items = (await db.QueryAsync<ItemRow>("SELECT number AS Number, item::text AS Item, picture AS Picture, width AS Width, height AS Height, cut AS Cut FROM snag_item WHERE room = @Room ORDER BY number", new { Room })).ToList();

        // Whole pictures from before only close-ups were kept. Each close-up is checked, all at once, because nobody sees the walk until this is done.
        var olds = await Task.WhenAll(items.Where(i => !i.Cut).Select(i => CutOldAsync(Room, JsonSerializer.Deserialize<Snag>(i.Item, StoreJson)!, i.Picture)));
        var snags = new List<Snag>();

        foreach (var item in items)
        {
            var snag = JsonSerializer.Deserialize<Snag>(item.Item, StoreJson)!;
            var shot = item.Picture == null ? null : new Shot(item.Picture, item.Width, item.Height);

            if (!item.Cut)
            {
                // One that could not be checked is deleted too, so that nothing unchecked is left of a walk that somebody has open
                var old = olds.First(o => o.Snag.Number == item.Number);
                await WriteOldAsync(db, Room, old);
                (snag, shot) = (old.Snag, old.Shot);
            }

            if (shot != null)
            {
                _shots[item.Number] = shot;
            }

            snags.Add(snag);
        }

        var walk = new Walk(row.Brief, row.At) { Summary = row.Summary, Snags = snags };

        // Results for texts that the walk no longer has are of no use
        var keys = walk.Texts().Select(Checked.Key).ToArray();
        await db.ExecuteAsync("DELETE FROM snag_check WHERE room = @Room AND NOT text_key = ANY(@keys)", new { Room, keys });
        var stored = await db.QueryAsync<CheckRow>("SELECT text_key AS Key, fit AS IsFit FROM snag_check WHERE room = @Room", new { Room });
        _checked = new Checked(stored.Select(c => (c.Key, c.IsFit)));

        _owner = new Holder(row.UserId, row.Key, row.Helpers, row.Sample);
        _isShared.Value = row.Shared;
        _walk.Value = walk;
    }

    /// <summary>
    /// A fault from before only close-ups were kept has the whole picture. It is cut to what the page always showed of it, and the close-up is
    /// kept only when the check for people and papers passes it, as for a new fault. A picture without a mark was shown whole, so it is not kept.
    /// </summary>
    private static async Task<Old> CutOldAsync(string room, Snag snag, byte[]? whole)
    {
        Shot? shot = null;
        Mark? mark = null;
        bool? isPlain = null;

        if (whole != null && Checks.CutsOld(snag))
        {
            try
            {
                (shot, mark) = CutOut(whole, snag.Mark);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                // The picture can't be read, so there is nothing of it to keep
                Log.Instance.Warning($"The picture of fault {snag.Number} in walk {Walk.Tag(room)} could not be cut and was deleted: {Walk.Kind(e)}");
            }
        }

        if (shot != null)
        {
            try
            {
                isPlain = await Guard.IsPlainPictureAsync(shot.Data);
            }
            catch (Guard.NotCheckedException)
            {
                // Not looked at is not passed. The caller decides whether the picture waits or goes.
            }
        }

        var wasLookedAt = shot == null || isPlain != null;
        return Checks.KeepsOld(snag, shot != null, isPlain) ? new Old(snag with { Mark = mark }, shot, wasLookedAt) : new Old(snag, null, wasLookedAt);
    }

    private static Task WriteOldAsync(DbConnection db, string room, Old old) =>
        db.ExecuteAsync("UPDATE snag_item SET item = @item::jsonb, picture = @picture, width = @width, height = @height, cut = true WHERE room = @room AND number = @Number",
            new { room, old.Snag.Number, item = JsonSerializer.Serialize(old.Snag, StoreJson), picture = old.Shot?.Data, width = old.Shot?.Width ?? 0, height = old.Shot?.Height ?? 0 });

    /// <summary>Cuts the whole pictures that are left from before, also of walks that nobody opens.</summary>
    /// <returns>How many pictures were cut or deleted.</returns>
    private static async Task<int> CutAllOldAsync(DbConnection db)
    {
        var count = 0;

        // One at a time, because a whole picture is large
        while (await db.QueryFirstOrDefaultAsync<OldRow>("SELECT room AS Room, item::text AS Item, picture AS Picture FROM snag_item WHERE NOT cut LIMIT 1") is { } row)
        {
            var old = await CutOldAsync(row.Room, JsonSerializer.Deserialize<Snag>(row.Item, StoreJson)!, row.Picture);

            if (!old.WasLookedAt)
            {
                // The check is down. Nobody has these walks open, so the pictures wait for the next day rather than being deleted unseen.
                Log.Instance.Warning($"The close-up of an earlier picture in walk {Walk.Tag(row.Room)} could not be checked, so the earlier pictures wait for the next day");
                break;
            }

            await WriteOldAsync(db, row.Room, old);
            count++;
        }

        return count;
    }

    /// <summary>The close-up of a fault, as a new picture without anything else that the camera saw.</summary>
    private static (Shot Shot, Mark? Mark) CutOut(byte[] whole, Mark? mark)
    {
        // The browser says how large its picture is, and the picture itself is what counts
        var (width, height) = ImageUtils.GetImageDimensions(whole);
        var cut = Cut.Of(mark, width, height);
        var (bytes, w, h) = ImageUtils.EncodeJpeg(ImageUtils.Crop(whole, cut.X, cut.Y, cut.Width, cut.Height), LongestSide, quality: 82);
        return (new Shot(bytes, w, h), cut.Mark);
    }

    /// <summary>Counts a use for a person and says whether the day still has room for it, in one step.</summary>
    private async Task<bool> TakeAsync(string userId, Use use)
    {
        await using var db = await OpenAsync();
        var count = await db.ExecuteScalarAsync<int>("""
            INSERT INTO snag_use (user_id, day, kind, count) VALUES (@userId, current_date, @kind, 1)
            ON CONFLICT (user_id, day, kind) DO UPDATE SET count = snag_use.count + 1 RETURNING count
            """, new { userId, kind = use.ToString() });
        return Limits.Allows(use, count);
    }

    /// <summary>Begins a walk for the person who pressed. A link can't begin one, so nobody is made the owner of a walk by opening a link.</summary>
    private async Task StartAsync(string brief, bool isSample = false)
    {
        brief = Walk.Clean(brief, LongestBrief);
        var use = isSample ? Use.Sample : Use.Walk;

        if (brief.Length == 0)
        {
            throw new UserException("Say what you are checking.");
        }

        if (!await TakeAsync(ReactiveScope.UserId, use))
        {
            throw new UserException(Limits.Enough(use));
        }

        var room = RandomNumberGenerator.GetString(Letters, RoomLength);

        await using (var db = await OpenAsync())
        {
            await db.ExecuteAsync("INSERT INTO snag_walk (room, user_id, brief, key, at, sample) VALUES (@room, @UserId, @brief, @key, now(), @isSample)",
                new { room, ReactiveScope.UserId, brief, key = NewKey(), isSample });
        }

        await GoAsync(app.JoinUrl(new { room }));
    }

    private static string NewKey() => RandomNumberGenerator.GetString(Letters, RoomLength);

    private async Task<IEnumerable<EarlierWalk>> EarlierAsync(string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryAsync<EarlierWalk>("""
            SELECT w.room AS Room, w.brief AS Brief, w.at AS At, count(i.number) FILTER (WHERE NOT coalesce((i.item->>'isRemoved')::boolean, false)) AS Snags
            FROM snag_walk w LEFT JOIN snag_item i ON i.room = w.room WHERE w.user_id = @userId GROUP BY w.room ORDER BY w.at DESC LIMIT @EarlierShown
            """, new { userId, EarlierShown });
    }

    private void Save(Snag snag) => SaveInBackground($"fault {snag.Number}", db =>
    {
        // The newest state, because two changes of one fault may reach this in either order
        var now = _walk.Value?.Snags.FirstOrDefault(s => s.Number == snag.Number) ?? snag;
        var shot = now.KeepsPicture ? _shots.GetValueOrDefault(snag.Number) : null;

        // Nothing is written when the walk was deleted meanwhile, so a late save can't bring it back
        return db.ExecuteAsync("""
            INSERT INTO snag_item (room, number, item, picture, width, height, cut)
            SELECT @Room, @Number, @item::jsonb, @picture, @width, @height, true WHERE EXISTS (SELECT 1 FROM snag_walk WHERE room = @Room)
            ON CONFLICT (room, number) DO UPDATE SET item = EXCLUDED.item, picture = EXCLUDED.picture, width = EXCLUDED.width, height = EXCLUDED.height, cut = true
            """, new { Room, now.Number, item = JsonSerializer.Serialize(now, StoreJson), picture = shot?.Data, width = shot?.Width ?? 0, height = shot?.Height ?? 0 });
    });

    /// <summary>Keeps what a check said of a text of this walk, so that it is not checked again when the walk starts again.</summary>
    private void SaveCheck(string text, bool isFit) => SaveInBackground("a check", db => db.ExecuteAsync("""
        INSERT INTO snag_check (room, text_key, fit) SELECT @Room, @key, @isFit WHERE EXISTS (SELECT 1 FROM snag_walk WHERE room = @Room)
        ON CONFLICT (room, text_key) DO UPDATE SET fit = EXCLUDED.fit
        """, new { Room, key = Checked.Key(text), isFit }), isLossTold: false);

    private void SaveSummary() => SaveInBackground("the summary", db =>
        db.ExecuteAsync("UPDATE snag_walk SET summary = @Summary WHERE room = @Room", new { Summary = _walk.Value?.Summary ?? "", Room }));

    /// <param name="isLossTold">False for what can be made again, so its loss is nothing the person has to know.</param>
    private void SaveInBackground(string what, Func<DbConnection, Task> save, bool isLossTold = true) => Task.Run(async () =>
    {
        await _saving.WaitAsync();

        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await using var db = await OpenAsync();
                    await save(db);
                    return;
                }
                catch (Exception e) when (attempt < 4)
                {
                    Log.Instance.Warning($"Saving {what} of walk {Tag} failed on try {attempt}: {Walk.Kind(e)}");
                    await Task.Delay(TimeSpan.FromSeconds(attempt), app.StoppingToken);
                }
            }
        }
        catch (Exception e)
        {
            // The kind and the place in the code, and not the message, which can have the words that were being saved
            Log.Instance.Error($"Saving {what} of walk {Tag} failed: {Walk.Kind(e)}\n{e.StackTrace}");
            _notSaved.Value = _notSaved.Value || isLossTold;
        }
        finally
        {
            _saving.Release();
        }
    }).ObserveInBackground();
}
