/// <summary>A song on somebody's shelf.</summary>
public sealed record Kept(string Id, string Name);

// What the app keeps:
//   hum_song  a song as notes, under the id in its link, and the singer's voice when the singer chose that. Whose: the one who kept it.
//   hum_used  how many AI answers and kept songs a person has had on one day. Whose: that person.
public partial class HumApp
{
    private const int MostKept = 100;
    private const int VoiceRate = 16000;
    private const int LongestVoice = VoiceRate * 25;

    /// <summary>How many of its last hums a page holds the recording of (TAKES_HELD in play.ts).</summary>
    private const int TakesHeld = 21;

    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(8);

    /// <summary>Somebody has deleted their data, told to every instance of the app.</summary>
    [Ikon.Teleport.Teleport]
    private sealed partial record Forgotten(string UserId, long At, List<string> Songs);

    private static readonly GlobalSignal<Forgotten> SomebodyForgotten = new();

    private readonly Keeping _keeping = new();

    // The kept songs whose names are being checked now
    private readonly ConcurrentDictionary<string, bool> _checking = new();

    private readonly ClientReactive<IReadOnlyList<Kept>> _shelf = new([]);
    private readonly ClientReactive<bool> _isShelfOpen = new(false);
    private readonly ClientReactive<bool> _isKeeping = new(false);
    private readonly ClientReactive<string> _nameDraft = new("");

    /// <summary>The number of the page's last hum, which it holds the recording of.</summary>
    private readonly ClientReactive<int> _take = new(0);
    private readonly ClientReactive<bool> _withVoice = new(false);

    /// <summary>The kept song and the hum whose recording the page is to send: "id:take".</summary>
    private readonly ClientReactive<string> _sendVoiceFor = new("");

    private sealed record KeptRow(string Id, string Name);

    private sealed record SongRow(string Name, string Song, bool IsChecked);

    private async Task<DbConnection> OpenDatabaseAsync()
    {
        var connection = await app.DatabaseAsync();
        await connection.OpenAsync();
        return connection;
    }

    private async Task CreateTableAsync()
    {
        await using var db = await OpenDatabaseAsync();
        await db.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS hum_song (id text PRIMARY KEY, user_id text NOT NULL, name text NOT NULL, song jsonb NOT NULL, voice bytea, at timestamptz NOT NULL DEFAULT now());
            ALTER TABLE hum_song ADD COLUMN IF NOT EXISTS is_checked boolean NOT NULL DEFAULT false;
            ALTER TABLE hum_song ADD COLUMN IF NOT EXISTS used_at timestamptz NOT NULL DEFAULT now();
            CREATE INDEX IF NOT EXISTS hum_song_user ON hum_song (user_id, at DESC);
            CREATE TABLE IF NOT EXISTS hum_used (user_id text NOT NULL, day date NOT NULL, what text NOT NULL, used integer NOT NULL, PRIMARY KEY (user_id, day, what));
            """);
    }

    private async Task LoadShelfAsync(int client, string userId)
    {
        try
        {
            await using var db = await OpenDatabaseAsync();

            // Somebody who comes back still uses their songs. Once a day is often enough to say so
            await db.ExecuteAsync("UPDATE hum_song SET used_at = now() WHERE user_id = @userId AND used_at < now() - interval '1 day'", new { userId });
            var rows = await db.QueryAsync<KeptRow>("SELECT id AS Id, name AS Name FROM hum_song WHERE user_id = @userId ORDER BY at DESC LIMIT @MostKept", new { userId, MostKept });
            _shelf.SetFor(client, [.. rows.Select(r => new Kept(r.Id, r.Name))]);
        }
        catch (Exception e)
        {
            // The band plays without the shelf
            Log.Instance.Warning($"The songs of user {userId} could not be read: {e.Message}");
        }
    }

    /// <summary>Reads a kept song for everybody who has its link. A name that nobody has checked yet is checked now, and until then the song has the ready name.</summary>
    private async Task<Song?> FindSongAsync(string id)
    {
        await using var db = await OpenDatabaseAsync();
        var row = await db.QueryFirstOrDefaultAsync<SongRow>("UPDATE hum_song SET used_at = now() WHERE id = @id RETURNING name AS Name, song::text AS Song, is_checked AS IsChecked", new { id });

        if (row == null || JsonSerializer.Deserialize<Song>(row.Song) is not { } song || TuneRules.Check(song.Tune) is not { } tune)
        {
            return null;
        }

        if (!row.IsChecked)
        {
            CheckKeptName(id, row.Name);
        }

        return song with { Name = SongName.Shown(row.Name, row.IsChecked), Tune = tune };
    }

    /// <summary>Counts one more of what costs money.</summary>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    private async Task<string?> WhyNotAsync(string userId, Costly what)
    {
        await using var db = await OpenDatabaseAsync();
        var used = await db.QueryFirstAsync<int>("""
            INSERT INTO hum_used (user_id, day, what, used) VALUES (@userId, @day, @what, 1)
            ON CONFLICT (user_id, day, what) DO UPDATE SET used = hum_used.used + 1 RETURNING used
            """, new { userId, day = DateOnly.FromDateTime(DateTime.UtcNow), what = what.ToString() });
        return Allowance.WhyNot(what, used);
    }

    /// <summary>Keeps the song of a band under a new id, which its link needs. Nobody waits for the check of its name: the others see the name when it has passed.</summary>
    private async Task<string> KeepAsync(int client, string userId, string name)
    {
        var askedAt = DateTimeOffset.UtcNow;
        var band = BandOf(client);
        var (id, clean) = (NewId(), SongName.Clean(name));
        var song = band.View().Song;

        // The name that the band shows has been checked already
        var isChecked = clean == song.Name || clean == SongName.Ready;

        if (await WhyNotAsync(userId, Costly.Keep) is { } reason)
        {
            throw new UserException(reason);
        }

        var isKept = await _keeping.SaveAsync(userId, askedAt, async () =>
        {
            await using var db = await OpenDatabaseAsync();

            if (await db.ExecuteScalarAsync<int>("SELECT count(*) FROM hum_song WHERE user_id = @userId", new { userId }) >= MostKept)
            {
                throw new UserException("There is no room for more tunes. Delete one first.");
            }

            // The moment it was asked for is kept with it, because a deletion removes what was asked for before it and nothing later
            await db.ExecuteAsync("INSERT INTO hum_song (id, user_id, name, song, is_checked, at) VALUES (@id, @userId, @clean, @json::jsonb, @isChecked, @askedAt)",
                new { id, userId, clean, json = JsonSerializer.Serialize(song), isChecked, askedAt });
        });

        if (!isKept)
        {
            throw new UserException("Your data was deleted just now. Keep the tune again.");
        }

        band.SetKept(id);

        if (isChecked)
        {
            band.Rename(id, clean);
        }
        else
        {
            CheckKeptName(id, clean, client);
        }

        await ShowAsync(band, isChanged: false);
        await LoadShelfAsync(client, userId);
        return id;
    }

    /// <param name="client">The page of the person who chose the name just now, who is told when it can't be used.</param>
    private void CheckKeptName(string id, string name, int? client = null)
    {
        if (_checking.TryAdd(id, true))
        {
            CheckKeptNameAsync(id, name, client).ObserveInBackground();
        }
    }

    private async Task CheckKeptNameAsync(string id, string name, int? client)
    {
        try
        {
            var clock = Stopwatch.StartNew();
            var shown = await IsFineNameAsync(name) ? name : SongName.Ready;
            await using var db = await OpenDatabaseAsync();

            // The song may be gone by now, or have been checked by another instance
            if (await db.QueryFirstOrDefaultAsync<string>("UPDATE hum_song SET name = @shown, is_checked = true WHERE id = @id AND name = @name AND NOT is_checked RETURNING user_id", new { id, name, shown }) is not { } owner)
            {
                return;
            }

            Log.Instance.Info($"The name of song {id} was checked in {clock.ElapsedMilliseconds} ms: {(shown == name ? "fine" : "refused")}");

            foreach (var band in _bands.Values.Distinct().Where(b => b.Rename(id, shown)))
            {
                await ShowAsync(band, isChanged: false);
            }

            foreach (var page in app.Clients.Where(c => c.UserId == owner && _bands.ContainsKey(c.SessionId)))
            {
                await LoadShelfAsync(page.SessionId, owner);
            }

            if (shown != name && client is { } asker)
            {
                _problem.SetFor(asker, $"That name can't be used, so the tune is kept as {SongName.Ready}.");
            }
        }
        catch (Exception e)
        {
            // The song keeps the ready name for the others, and is checked again when somebody opens it
            Log.Instance.Warning($"The name of song {id} could not be checked: {e.Message}");
        }
        finally
        {
            _checking.TryRemove(id, out _);
        }
    }

    /// <summary>Whether a name that a person wrote may be shown to others. The check for all ages judges sentences, and a bare name says too little to it, so a second model reads it too.</summary>
    private async Task<bool> IsFineNameAsync(string name)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        limit.CancelAfter(LongestCheck);
        var fit = IsForAllAgesAsync(name, limit.Token);
        var judged = Emerge.Run<NameIdea>(LLMModel.Gemini38Flash, pass =>
        {
            pass.SystemPrompt = NameIdea.Guide;
            pass.Command = $"The name: {JsonSerializer.Serialize(name)}";
            pass.ReasoningEffort = ReasoningEffort.Minimal;
        }, limit.Token).AsTask();
        await Task.WhenAll(fit, judged);
        return await fit && (await judged).IsFine;
    }

    /// <summary>Whether everybody may read something.</summary>
    private static async Task<bool> IsForAllAgesAsync(string text, CancellationToken stop)
    {
        using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
        var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(TimeSpan.FromSeconds(5), stop);
        return SongName.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
    }

    /// <summary>The same for what the AI wrote. What could not be checked is not shown.</summary>
    private async Task<bool> IsShownAsync(string text)
    {
        try
        {
            return await IsForAllAgesAsync(text, app.StoppingToken);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Something the AI wrote could not be checked: {e.Message}");
            return false;
        }
    }

    /// <summary>Whether the page of this person holds the recording of the hum that the band's tune came from.</summary>
    private bool HasVoice(BandView band) => band.Take is { } take && take.Client == ReactiveScope.ClientId && take.Number <= _take.Value && take.Number > _take.Value - TakesHeld;

    private void OpenKeep(Band band)
    {
        _nameDraft.Value = band.View().Song.Name;
        _withVoice.Value = false;
        _isKeeping.Value = true;
    }

    private async Task KeepFromDialogAsync()
    {
        // The hum that this tune came from, which need not be the last one after an undo
        var view = BandOf(ReactiveScope.ClientId).View();
        var take = _withVoice.Value && HasVoice(view) ? view.Take : null;
        var id = await KeepAsync(ReactiveScope.ClientId, ReactiveScope.UserId, _nameDraft.Value);

        if (take != null)
        {
            // The browser has the voice, and sends it for this song only
            _sendVoiceFor.Value = $"{id}:{take.Number}";
        }
    }

    private void KeepVoice(HumVoice voice, int client)
    {
        if (voice.Song.Length == 0 || !_sendVoiceFor.ValueFor(client).StartsWith($"{voice.Song}:", StringComparison.Ordinal) || voice.Sound.Length is 0 or > LongestVoice)
        {
            return;
        }

        _sendVoiceFor.SetFor(client, "");
        // A database write would hold up everybody's messages
        Task.Run(async () =>
        {
            try
            {
                await using var db = await OpenDatabaseAsync();
                await db.ExecuteAsync("UPDATE hum_song SET voice = @Sound WHERE id = @Song", new { voice.Sound, voice.Song });
            }
            catch (Exception e)
            {
                Log.Instance.Error($"The voice for song {voice.Song} was not kept: {e}");
                _problem.SetFor(client, "The song is kept, but your voice could not be added.");
            }
        }).ObserveInBackground();
    }

    private async Task<byte[]?> VoiceOfAsync(string? id)
    {
        if (id == null)
        {
            return null;
        }

        await using var db = await OpenDatabaseAsync();
        return await db.QueryFirstOrDefaultAsync<byte[]?>("SELECT voice FROM hum_song WHERE id = @id", new { id });
    }

    private async Task<double> VoiceMsAsync(Band band)
    {
        if (band.View().KeptId is not { } id)
        {
            return 0;
        }

        await using var db = await OpenDatabaseAsync();
        return (await db.QueryFirstOrDefaultAsync<int?>("SELECT length(voice) FROM hum_song WHERE id = @id", new { id }) ?? 0) * 1000.0 / VoiceRate;
    }

    private async Task SendVoiceAsync(Band band, int client)
    {
        if (band.View().KeptId is { } id && await VoiceOfAsync(id) is { Length: > 0 } sound)
        {
            await app.SendMessageAsync(new HumVoice { Song = id, Sound = sound }, client);
        }
    }

    /// <summary>Plays a song from the shelf, or one that came with the app, for everybody who is here.</summary>
    private async Task PlayKeptAsync(string id)
    {
        var band = BandOf(ReactiveScope.ClientId);
        var ready = ReadyTunes.All.FirstOrDefault(s => s.Name == id);
        var song = ready ?? await FindSongAsync(id) ?? throw new UserException("That song isn't here any more.");
        _isShelfOpen.Value = false;
        var voice = ready == null ? await VoiceOfAsync(id) : null;

        if (voice is { Length: > 0 })
        {
            await app.SendMessageAsync(new HumVoice { Song = id, Sound = voice }, band.Clients);
        }

        band.Begin(song, Now, keptId: ready == null ? id : null, voiceMs: (voice?.Length ?? 0) * 1000.0 / VoiceRate);
        await ShowAsync(band, isChanged: true);
    }

    private async Task DeleteAsync(string id)
    {
        await using var db = await OpenDatabaseAsync();
        await db.ExecuteAsync("DELETE FROM hum_song WHERE id = @id AND user_id = @UserId", new { id, ReactiveScope.UserId });
        var band = BandOf(ReactiveScope.ClientId);
        band.SetLost(id);
        await ShowAsync(band, isChanged: false);
        await LoadShelfAsync(ReactiveScope.ClientId, ReactiveScope.UserId);
    }

    /// <summary>"Delete my data": every kept song with its voice. Only today's count stays, or deleting would lift the limit.</summary>
    private async Task DeleteMineAsync()
    {
        _isAbout.Value = false;
        _problem.Value = null;
        await ForgetEverywhereAsync(ReactiveScope.UserId);
    }

    /// <summary>The platform has deleted the rows that name the person. This also reaches the bands that play their songs.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args) => await ForgetEverywhereAsync(args.UserId);

    private async Task ForgetEverywhereAsync(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        var songs = await ForgetAsync(userId, now, []);
        await SomebodyForgotten.PublishAsync(new Forgotten(userId, now.ToUnixTimeMilliseconds(), songs));
    }

    /// <summary>Another instance may have kept something of theirs just before it heard, so each one deletes again after its last write.</summary>
    private void HearForgotten(Forgotten somebody) => HearForgottenAsync(somebody).ObserveInBackground();

    private async Task HearForgottenAsync(Forgotten somebody)
    {
        try
        {
            await ForgetAsync(somebody.UserId, DateTimeOffset.FromUnixTimeMilliseconds(somebody.At), somebody.Songs);
        }
        catch (Exception e)
        {
            // The instance that they asked has deleted what is kept, and here nothing from before is written any more
            Log.Instance.Warning($"Room {app.SessionIdentity.Room} could not delete again what user {somebody.UserId} deleted: {e.Message}");
        }
    }

    /// <param name="gone">Songs of theirs that another instance has deleted already.</param>
    /// <returns>The ids of all their songs that are gone now.</returns>
    private async Task<List<string>> ForgetAsync(string userId, DateTimeOffset now, IReadOnlyList<string> gone)
    {
        List<string> songs = [.. gone];

        // From here on nothing that began before is written
        await _keeping.ForgetAsync(userId, now, async () =>
        {
            await using var db = await OpenDatabaseAsync();
            // Every instance deletes for the same moment, so a song that was kept after it stays wherever the news comes late
            songs.AddRange(await db.QueryAsync<string>("DELETE FROM hum_song WHERE user_id = @userId AND at <= @now RETURNING id", new { userId, now }));
        });

        foreach (var band in _bands.Values.Distinct())
        {
            if (songs.Count(band.SetLost) > 0)
            {
                await ShowAsync(band, isChanged: false);
            }
        }

        foreach (var page in app.Clients.Where(c => c.UserId == userId && _bands.ContainsKey(c.SessionId)))
        {
            _shelf.SetFor(page.SessionId, []);
            _sendVoiceFor.SetFor(page.SessionId, "");
        }

        return songs;
    }

    /// <summary>Deletes the songs that nobody has opened for 90 days, and whose owner hasn't been here either.</summary>
    [Scheduled(Daily = "03:40", TimeZone = "UTC")]
    public async Task CleanUpAsync()
    {
        await using var db = await OpenDatabaseAsync();
        var count = await db.ExecuteAsync("""
            DELETE FROM hum_used WHERE day < current_date - 1;
            DELETE FROM hum_song WHERE used_at < now() - interval '90 days';
            """);

        if (count > 0)
        {
            Log.Instance.Info($"The daily clean-up deleted {count} rows that nobody has used for long");
        }
    }
}
