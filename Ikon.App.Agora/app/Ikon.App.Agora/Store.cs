// What a room says and makes is kept in the app's database, so a room that stops (idle, a deploy) opens again as
// it was. Each made thing is a row, and each of its versions is a row of its own that is never changed. Restoring
// an old version adds a new one. Rows go when a person deletes their data, when the person who opened the room
// deletes it, and when nobody used the room for 90 days (AgoraApp.Forget.cs).
//
// The work code changes only the in-memory lists. A single writer compares them with what it saved last
// and writes the difference, one query at a time, retrying until the database accepts it. Only what passed the
// check is in those lists as something to save: a waiting message, a draft and a text being written are not.
// A made thing's brief is saved with it unchecked. It is the AI's own summary of the request, which only the AI reads.
public partial class AgoraApp
{
    // Rows of schema 1 are from before anything was checked. They are not loaded, and they go with their room.
    // Rows of schema 2 are from before a page was cleaned and a painting was looked at: CheckOldAsync does both before anybody sees them.
    private const int SchemaVersion = 3;
    private const int CheckedSchema = 2;
    private const int LinesKept = 1000;
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LoadRetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LoadBudget = TimeSpan.FromSeconds(15);
    internal static readonly JsonSerializerOptions StoreJson = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly SemaphoreSlim _saveKick = new(0);
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly Dictionary<string, Document> _savedDocuments = new();
    private readonly Dictionary<string, int> _savedVersions = new();
    private readonly Dictionary<long, RoomLine> _savedLines = new();
    private bool _saving;
    private bool _hasTables;

    // Who opened the room and may delete it. Null for a room from before this was kept, and after that person deleted their data.
    [ServerOnly]
    private readonly Reactive<string?> _opener = new((string?)null);
    private int _claimed;

    // What the room said before it last stopped, for the voice, which starts each instance with no memory.
    private string _earlier = "";

    private string RoomKey => app.SessionIdentity.Room ?? "";

    // The room's id opens the room, so logs name the room by this instead.
    private string RoomTag => Tag.Of(RoomKey);

    private sealed record ItemRow(string Id, string Doc, string? UserId);

    private sealed record VersionRow(string ItemId, int Number, string Content, string Note, DateTime At);

    private sealed record LineRow(string Line);

    // What an item row keeps besides its versions. A text that is being written and the messages that steered a thing are not kept.
    private sealed record StoredItem(int Schema, string Title, MockupKind? Kind, DocumentState State, string Brief, DateTimeOffset Created);

    private async Task<DbConnection> OpenAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();

        if (!_hasTables)
        {
            await connection.ExecuteAsync("""
                CREATE TABLE IF NOT EXISTS agora_items (
                    id text PRIMARY KEY,
                    room text NOT NULL,
                    created_at timestamptz NOT NULL,
                    updated_at timestamptz NOT NULL,
                    doc jsonb NOT NULL);
                CREATE INDEX IF NOT EXISTS agora_items_room ON agora_items (room, created_at);
                ALTER TABLE agora_items ADD COLUMN IF NOT EXISTS user_id text;
                CREATE INDEX IF NOT EXISTS agora_items_user ON agora_items (user_id);

                CREATE TABLE IF NOT EXISTS agora_versions (
                    item_id text NOT NULL,
                    number integer NOT NULL,
                    content text NOT NULL,
                    note text NOT NULL,
                    created_at timestamptz NOT NULL,
                    PRIMARY KEY (item_id, number));

                CREATE TABLE IF NOT EXISTS agora_lines (
                    room text NOT NULL,
                    seq bigint NOT NULL,
                    line jsonb NOT NULL,
                    PRIMARY KEY (room, seq));
                ALTER TABLE agora_lines ADD COLUMN IF NOT EXISTS user_id text;
                CREATE INDEX IF NOT EXISTS agora_lines_user ON agora_lines (user_id);

                CREATE TABLE IF NOT EXISTS agora_rooms (
                    room text PRIMARY KEY,
                    opened_by text,
                    claimed boolean NOT NULL DEFAULT false,
                    used_at timestamptz NOT NULL DEFAULT now());

                CREATE TABLE IF NOT EXISTS agora_use (
                    user_id text NOT NULL,
                    day date NOT NULL,
                    kind text NOT NULL,
                    used integer NOT NULL,
                    PRIMARY KEY (user_id, day, kind));

                CREATE TABLE IF NOT EXISTS agora_erased (
                    who text PRIMARY KEY,
                    at timestamptz NOT NULL);

                CREATE TABLE IF NOT EXISTS agora_names (
                    user_id text PRIMARY KEY,
                    name text NOT NULL,
                    used_at timestamptz NOT NULL DEFAULT now());
                """);
            _hasTables = true;
        }

        return connection;
    }

    /// <summary>Counts one more of what costs money against the person's day.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    private async Task<string?> TakeAsync(string userId, Use use)
    {
        await using var db = await OpenAsync();
        var used = await db.QueryFirstAsync<int>("""
            INSERT INTO agora_use (user_id, day, kind, used) VALUES (@userId, @day, @kind, 1)
            ON CONFLICT (user_id, day, kind) DO UPDATE SET used = agora_use.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), kind = use.ToString() });
        return Allowance.WhyNot(use, used);
    }

    /// <summary>Whether the person has a version left today, before work is started for them. Counts nothing.</summary>
    private async Task<string?> WhyNoVersionAsync(string userId)
    {
        await using var db = await OpenAsync();
        var used = await db.QueryFirstOrDefaultAsync<int>("SELECT used FROM agora_use WHERE user_id = @userId AND day = @day AND kind = @kind",
            new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), kind = Use.Version.ToString() });
        return Allowance.WhyNot(Use.Version, used + 1) is { } enough ? $"{NameOf(userId)} {enough}" : null;
    }

    /// <summary>The name a person gave, in whichever room. Reading it counts as using it, so a name in use does not expire.</summary>
    private async Task<string?> StoredNameAsync(string userId)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstOrDefaultAsync<string?>("UPDATE agora_names SET used_at = now() WHERE user_id = @userId RETURNING name", new { userId });
    }

    /// <summary>Keeps a checked name for every room.</summary>
    /// <param name="began">When the person typed it, before its check.</param>
    /// <returns>False when the person deleted their data after typing it, so it is not kept: the same statement looks at the deletion.</returns>
    private async Task<bool> KeepNameAsync(string userId, string name, DateTimeOffset began)
    {
        await using var db = await OpenAsync();
        return await db.ExecuteAsync("""
            INSERT INTO agora_names (user_id, name)
            SELECT @userId, @name
            WHERE NOT EXISTS (SELECT 1 FROM agora_erased WHERE who = @who AND at >= @began)
            ON CONFLICT (user_id) DO UPDATE SET name = EXCLUDED.name, used_at = now()
            """, new { userId, name, who = WhoTag(userId), began = began.UtcDateTime }) > 0;
    }

    /// <summary>Whether the person deleted their data at or after a time, in whichever room.</summary>
    private async Task<bool> DeletedSinceAsync(string userId, DateTimeOffset began)
    {
        await using var db = await OpenAsync();
        return await db.QueryFirstAsync<bool>("SELECT EXISTS (SELECT 1 FROM agora_erased WHERE who = @who AND at >= @began)", new { who = WhoTag(userId), began = began.UtcDateTime });
    }

    private async Task OpenStoreAsync()
    {
        // The server gives Main about 30 s to start, so loading gives up well before that.
        var giveUp = DateTimeOffset.UtcNow + LoadBudget;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await LoadRoomAsync();
                _saving = true;
                break;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                if (DateTimeOffset.UtcNow + LoadRetryDelay >= giveUp)
                {
                    // Saving into a room that could not be read would overwrite its chat, so this instance saves nothing.
                    Log.Instance.Error($"Agora room {RoomTag} could not load from the database and will not save: {ex.GetType().Name}");
                    return;
                }

                Log.Instance.Warning($"Agora room {RoomTag} could not load from the database (try {attempt}): {ex.GetType().Name}");

                try
                {
                    await Task.Delay(LoadRetryDelay, app.StoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        _documents.Changed += () => _saveKick.Release();
        Said.Lines.Changed += () => _saveKick.Release();
        app.OnStopping(SaveChangesAsync);
        _ = Task.Run(SaveLoopAsync);
        // A hot reload brings back changes made since the last save, so they are written now.
        _saveKick.Release();
    }

    private async Task LoadRoomAsync()
    {
        await using var connection = await OpenAsync();
        var room = RoomKey;

        // A room that already holds something is from before openers were kept, so nobody can claim it.
        _opener.Value = await connection.QueryFirstOrDefaultAsync<string?>("""
            INSERT INTO agora_rooms (room, claimed)
            VALUES (@room, EXISTS (SELECT 1 FROM agora_lines WHERE room = @room) OR EXISTS (SELECT 1 FROM agora_items WHERE room = @room))
            ON CONFLICT (room) DO UPDATE SET used_at = now()
            RETURNING opened_by
            """, new { room });

        var items = (await connection.QueryAsync<ItemRow>("SELECT id AS Id, doc::text AS Doc, user_id AS UserId FROM agora_items WHERE room = @room ORDER BY created_at", new { room })).ToList();
        var versions = (await connection.QueryAsync<VersionRow>("""
            SELECT v.item_id AS ItemId, v.number AS Number, v.content AS Content, v.note AS Note, v.created_at AS At
            FROM agora_versions v JOIN agora_items i ON i.id = v.item_id
            WHERE i.room = @room ORDER BY v.item_id, v.number
            """, new { room })).ToLookup(v => v.ItemId);
        // Lines from before the check existed were never checked, so nobody is shown them. The query leaves them out
        // before it counts, or a room with many of them would load none of its newer lines.
        var rows = await connection.QueryAsync<LineRow>($"SELECT line::text AS Line FROM (SELECT seq, line FROM agora_lines WHERE room = @room AND line->>'checked' = 'true' ORDER BY seq DESC LIMIT {LinesKept}) recent ORDER BY seq", new { room });
        var lines = rows.Select(row => ReadOrSkip<RoomLine>(row.Line, "line")).OfType<RoomLine>().Where(l => l.Checked).ToList();
        // New lines are numbered after every stored one, the unchecked too, so a new line never takes an old one's row
        var top = await connection.QueryFirstAsync<long>("SELECT COALESCE(max(seq), 0) FROM agora_lines WHERE room = @room", new { room });

        // After a hot reload the lists are already in memory, so only the items they lack are added.
        var held = _documents.Select(d => d.Id).ToHashSet();
        var loaded = new List<Document>();
        var old = new List<Document>();

        foreach (var row in items)
        {
            if (held.Contains(row.Id) || ReadOrSkip<StoredItem>(row.Doc, "item") is not { Schema: >= CheckedSchema } stored)
            {
                continue;
            }

            var kept = versions[row.Id].ToList();
            _savedVersions[row.Id] = kept.Count;

            // Running work ends when the room stops, so a thing that was being made is shown as stopped, with the versions it finished.
            var state = stored.State == DocumentState.Writing ? DocumentState.Stopped : stored.State;
            var doc = new Document(row.Id, stored.Title, stored.Kind is null && kept.Count > 0 ? kept[^1].Content : "", state, [],
                Kind: stored.Kind,
                Versions: [.. kept.Select(v => v.Content)],
                Brief: stored.Brief,
                Notes: [.. kept.Select(v => new VersionNote(v.Note, new DateTimeOffset(DateTime.SpecifyKind(v.At, DateTimeKind.Utc))))],
                Created: stored.Created,
                UserId: row.UserId);

            if (stored.Schema < SchemaVersion)
            {
                old.Add(doc);
                continue;
            }

            loaded.Add(doc);
            _savedDocuments[doc.Id] = doc;
        }

        _documents.AddRange(loaded);

        if (Said.Lines.Count == 0)
        {
            Said.Restore(lines, top);

            foreach (var line in lines.Where(l => l.Kind == LineKind.Person && l.UserId is not null))
            {
                _people.TryAdd(line.UserId!, line.Who);
            }

            foreach (var line in lines)
            {
                _savedLines[line.Seq] = line;
            }

            _earlier = Earlier();
        }

        lock (_made)
        {
            var named = _made.Select(m => m.Id).ToHashSet();
            _made.AddRange(_documents.Where(d => !named.Contains(d.Id)).Select(d => (d.Id, d.Title)));
        }

        // Old messages were answered before the stop, so the floor waits for new ones.
        _answeredThrough = Said.Head;

        if (old.Count > 0)
        {
            CheckOldAsync(old).ObserveInBackground();
        }

        // Paintings are kept as SVG; their pictures are drawn again in the background, outside the list's lock.
        foreach (var painting in _documents.Where(d => d.Kind == MockupKind.Painting && d.Pictures is null && d.Versions is { Count: > 0 }).ToList())
        {
            _ = Task.Run(() =>
            {
                var pictures = PicturesFor(painting);
                _documents.ReplaceWhere(d => d.Id == painting.Id && d.Pictures is null && d.Versions?.Count == pictures.Count, d => d with { Pictures = pictures });
            });
        }
    }

    // Things made before pages were cleaned and paintings were looked at. Each is shown again only once that is done:
    // a page loses what could contact another computer and the pictures it carries, which nothing checked, and a
    // painting is checked as new ones are. One that does not pass stays unseen and goes when its room expires.
    private async Task CheckOldAsync(List<Document> old)
    {
        foreach (var made in old)
        {
            IReadOnlyList<string> versions = made.Versions ?? [];
            List<byte[]>? drawn = null;

            if (made.Kind == MockupKind.Painting)
            {
                var pictures = versions.Select(Rasterize).ToList();
                drawn = pictures;
                var fits = new List<Fit>();

                for (var i = 0; i < versions.Count && fits.All(f => f == Fit.Fine); i++)
                {
                    fits.Add(await Guard.CheckAsync(Guard.Painted(versions[i]), pictures[i].Length > 0 ? [new Picture(pictures[i], "image/png")] : null));
                }

                if (fits.Any(f => f != Fit.Fine))
                {
                    continue;
                }
            }
            else if (made.Kind is not null)
            {
                versions = [.. versions.Select(page => MadePage.Clean(page, keepPictures: false).Html)];
                await using var db = await OpenAsync();

                for (var i = 0; i < versions.Count; i++)
                {
                    await db.ExecuteAsync("UPDATE agora_versions SET content = @content WHERE item_id = @id AND number = @number", new { content = versions[i], id = made.Id, number = i + 1 });
                }
            }

            var kept = made with { Versions = versions, Pictures = drawn };

            // Not when its person deleted their data while it was looked at
            if (!IsGoneHere(kept.UserId, kept.Created))
            {
                _documents.Add(kept);

                lock (_made)
                {
                    _made.Add((kept.Id, kept.Title));
                }
            }
        }
    }

    // The lines the voice reads from before it lost its memory. They leave out the times, because those would go out of date.
    private string Earlier() => string.Join("\n", Said.Lines.TakeLast(20).Select(l => $"{(l.Kind == LineKind.Person ? l.Who : "AI")}: {l.Text}"));

    /// <summary>The first person into a new room opened it, and is the one who may delete it.</summary>
    private async Task ClaimAsync(string userId)
    {
        if (!_saving || Interlocked.Exchange(ref _claimed, 1) == 1)
        {
            return;
        }

        try
        {
            await using var db = await OpenAsync();
            var opener = await db.QueryFirstOrDefaultAsync<string?>("""
                INSERT INTO agora_rooms (room, opened_by, claimed) VALUES (@room, @userId, true)
                ON CONFLICT (room) DO UPDATE SET opened_by = @userId, claimed = true WHERE NOT agora_rooms.claimed
                RETURNING opened_by
                """, new { room = RoomKey, userId });
            _opener.Value = opener ?? _opener.Value;
        }
        catch (Exception e)
        {
            // The room works without an opener; the next person to join tries again
            Log.Instance.Warning($"Agora room {RoomTag} could not record who opened it: {e.GetType().Name}");
            Interlocked.Exchange(ref _claimed, 0);
        }
    }

    // A row that can no longer be read (a renamed value, broken JSON) is skipped, so the room still opens.
    private T? ReadOrSkip<T>(string json, string what) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, StoreJson);
        }
        catch (JsonException ex)
        {
            Log.Instance.Warning($"Agora room {RoomTag} skipped an unreadable {what}: {ex.GetType().Name}");
            return null;
        }
    }

    private async Task SaveLoopAsync()
    {
        var ct = app.StoppingToken;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _saveKick.WaitAsync(ct);
                // Changes come in bursts (a streamed reply, a section written), so they are saved together.
                await Task.Delay(SaveDelay, ct);

                while (_saveKick.CurrentCount > 0)
                {
                    await _saveKick.WaitAsync(ct);
                }

                await SaveChangesAsync();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Nothing was marked saved, so the next try writes the same changes again.
                Log.Instance.Warning($"Agora room {RoomTag} could not save, retrying: {ex.GetType().Name}");
                _saveKick.Release();
                await Task.Delay(RetryDelay, ct);
            }
        }
    }

    private async Task SaveChangesAsync()
    {
        if (!_saving)
        {
            return;
        }

        await _saveGate.WaitAsync();

        try
        {
            var room = RoomKey;
            // A thing is saved once it has a version: before that nothing of it was checked
            var documents = _documents.ToList().Where(d => d.Versions is { Count: > 0 } && (!_savedDocuments.TryGetValue(d.Id, out var saved) || !ReferenceEquals(saved, d))).ToList();
            var lines = Said.Lines.ToList().Where(l => !_savedLines.TryGetValue(l.Seq, out var saved) || !ReferenceEquals(saved, l)).ToList();

            if (documents.Count == 0 && lines.Count == 0)
            {
                return;
            }

            await using var connection = await OpenAsync();
            await connection.ExecuteAsync("UPDATE agora_rooms SET used_at = now() WHERE room = @room", new { room });

            foreach (var doc in documents)
            {
                var stored = new StoredItem(SchemaVersion, doc.Title, doc.Kind, doc.State, doc.Brief, doc.Created);
                var versions = doc.Versions ?? [];
                var from = _savedVersions.GetValueOrDefault(doc.Id);
                await using var transaction = await connection.BeginTransactionAsync();
                // A save that was on its way when the person deleted their data writes nothing: agora_erased says when they
                // did, and a thing's start is when it was asked for, before any check of it
                var kept = await connection.ExecuteAsync("""
                    INSERT INTO agora_items (id, room, created_at, updated_at, doc, user_id)
                    SELECT @id, @room, @created, now(), @doc::jsonb, @user::text
                    WHERE NOT EXISTS (SELECT 1 FROM agora_erased WHERE who = @who AND at >= @created)
                    ON CONFLICT (id) DO UPDATE SET updated_at = now(), doc = EXCLUDED.doc WHERE agora_items.room = @room
                    """, new { id = doc.Id, room, created = doc.Created.UtcDateTime, doc = JsonSerializer.Serialize(stored, StoreJson), user = doc.UserId, who = WhoTag(doc.UserId) }, transaction);

                for (var i = from; i < versions.Count && kept > 0; i++)
                {
                    var note = doc.Notes is { } notes && i < notes.Count ? notes[i] : new VersionNote("", doc.Created);
                    // A version is written once. A row with the same number is already this version, so it is left as it is.
                    await connection.ExecuteAsync("""
                        INSERT INTO agora_versions (item_id, number, content, note, created_at) VALUES (@id, @number, @content, @note, @at)
                        ON CONFLICT (item_id, number) DO NOTHING
                        """, new { id = doc.Id, number = i + 1, content = versions[i], note = note.Note, at = note.At.UtcDateTime }, transaction);
                }

                await transaction.CommitAsync();
                _savedDocuments[doc.Id] = doc;
                _savedVersions[doc.Id] = Math.Max(from, versions.Count);
            }

            foreach (var line in lines)
            {
                var user = line.UserId ?? line.About;
                await connection.ExecuteAsync("""
                    INSERT INTO agora_lines (room, seq, line, user_id)
                    SELECT @room, @seq, @line::jsonb, @user::text
                    WHERE NOT EXISTS (SELECT 1 FROM agora_erased WHERE who = @who AND at >= @at)
                    ON CONFLICT (room, seq) DO UPDATE SET line = EXCLUDED.line, user_id = EXCLUDED.user_id
                    """, new { room, seq = line.Seq, line = JsonSerializer.Serialize(line, StoreJson), user, who = WhoTag(user), at = line.Since.UtcDateTime });
                _savedLines[line.Seq] = line;
            }
        }
        finally
        {
            _saveGate.Release();
        }
    }

    // How agora_erased names a person: not by their id, which it would otherwise keep after they asked for it to go.
    private static string WhoTag(string? userId) => userId is null ? "" : Tag.Of(userId, 32);
}
