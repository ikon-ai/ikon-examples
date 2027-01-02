return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per table (?room=). Without a room, the page goes to a new table.
public record SessionIdentity(string? Room);
public record ClientParameters();

[App]
[PersonalData("parley_used", "user_id")]
public partial class ParleyApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghijkmnpqrstuvwxyz23456789";
    private const int RoomLength = 10;

    // A phone that locks or a page that reloads comes back to the same seat
    private static readonly TimeSpan SeatIsKept = TimeSpan.FromSeconds(45);

    // The latest time each person's page closed
    private readonly ConcurrentDictionary<string, object> _departures = new();

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#DDD3C8",
        ["foreground"] = "#25211E",
        ["card"] = "#FBF8F4",
        ["card-foreground"] = "#25211E",
        ["muted"] = "#EDE6DD",
        ["muted-foreground"] = "#5E554D",
        ["border"] = "#C9BDB0",
        ["primary"] = "#1E2C5C",
        ["primary-foreground"] = "#FBF8F4",
        ["font-sans"] = "Figtree",
        ["font-body"] = "Figtree",
        ["font-heading"] = "Figtree",
        ["text-primary"] = "#25211E",
        ["text-secondary"] = "#3B3530",
        ["text-tertiary"] = "#5E554D",
        ["text-quaternary"] = "#5E554D",
    });

    private Audio Audio { get; } = new(app);

    private readonly Lock _gate = new();

    // Every line of the table. Each page is drawn only what its reader may see, so no page may read this itself
    [ServerOnly]
    private readonly Reactive<Table> _table = new(Table.Laid);

    // The line that is being heard
    private readonly Reactive<int?> _now = new(null);

    // What people are saying right now, by seat. Nothing has checked these words, so each is drawn only on its speaker's own page
    [ServerOnly]
    private readonly Reactive<ImmutableDictionary<string, string>> _live = new(ImmutableDictionary<string, string>.Empty);

    // Where names were kept before they were checked and got a file that ends by itself. Such a name fills only its own person's field, and it
    // is checked like a new one when they sit down. CleanUpAsync deletes the ones whose people don't come back
    [ServerOnly]
    private readonly PersistentUserReactive<Me?> _me = new(null);
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string> _languageDraft = new(Languages.Fallback);
    private readonly ClientReactive<string> _voiceDraft = new("high");
    private readonly ClientReactive<bool> _isMicOn = new(false);
    private readonly ClientReactive<bool> _isCopied = new(false);
    private readonly ClientReactive<bool> _isForgetting = new(false);

    // The key of the words that say what went wrong
    private readonly ClientReactive<string?> _problem = new(null);

    private Dictionary<string, Dictionary<string, string>> _words = [];

    private string Room => app.SessionIdentity.Room ?? "";

    // Anybody who knows the room code can sit down at the table, so the log gets this hash instead
    private string Tag => _tag ??= Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Room)))[..8].ToLowerInvariant();
    private string? _tag;

    // A user id is what the platform knows a person by, so no page gets anybody's. Each table makes its own marks, which say nothing at another table
    private readonly byte[] _seatKey = RandomNumberGenerator.GetBytes(16);

    private string SeatTag(string seatId) => Convert.ToHexStringLower(HMACSHA256.HashData(_seatKey, Encoding.UTF8.GetBytes(seatId)))[..12];

    private Seat? Mine => _table.Value.Find(ReactiveScope.UserId);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            Log.Instance.Error($"A UI action failed at table {Tag}: {args.Exception.GetType().Name}");
            _problem.Value = "failed";
        };

        _words = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(await app.Files.Private.ReadTextAsync("words.json"))!;

        app.OnStarting(new Store(app).CreateTablesAsync);

        app.OnClientJoined(async context =>
        {
            if (Room.Length == 0)
            {
                // Each new table is an instance of its own, so a person may open only so many a day
                if (await WhyNotTakeAsync(context.UserId, Costly.Tables) is { } why)
                {
                    _languageDraft.SetFor(context.ClientSessionId, Languages.ForLocale(context.Locale).Code);
                    _problem.SetFor(context.ClientSessionId, why);
                }
                else
                {
                    await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = RandomNumberGenerator.GetString(Letters, RoomLength) }), context.ClientSessionId);
                }

                return;
            }

            // The browser's language first, because reading what the person chose last time takes a moment
            _languageDraft.SetFor(context.ClientSessionId, Languages.ForLocale(context.Locale).Code);

            if (await KnownAsync(context.UserId) is { } me)
            {
                _nameDraft.SetFor(context.ClientSessionId, me.Name);
                _languageDraft.SetFor(context.ClientSessionId, me.Language);
                _voiceDraft.SetFor(context.ClientSessionId, me.IsLow ? "low" : "high");
            }

            // A visit keeps what is kept of the person for another 90 days. The page doesn't wait for that
            _keeper.ArriveAsync(context.UserId).ObserveInBackground(e => Log.Instance.Warning($"What is kept of user {context.UserId} could not be kept for longer: {e.GetType().Name}"));
        });

        app.OnClientLeft(async context => FreeSeatAsync(context.UserId).ObserveInBackground());

        if (Room.Length > 0)
        {
            // A table that was cut off for a moment may not have heard of a deletion, so it reads the marks of the deletions then
            SomebodyForgotten.Subscribe(somebody => Forget(somebody.UserId), onMissed: () => ForgetMissedAsync().ObserveInBackground(e => Log.Instance.Warning($"Table {Tag} could not read who deleted their data meanwhile: {e.GetType().Name}")));
            ListenToMicrophones();
            VoiceLinesAsync().ObserveInBackground(Unobserved);
        }

        UI.Root([Page.Default], content: Render);
    }

    /// <summary>People, guests and translations change the table at the same time, so every change goes through here.</summary>
    private T Change<T>(Func<Table, (Table, T)> change)
    {
        lock (_gate)
        {
            var (table, result) = change(_table.Value);
            _table.Value = table;
            return result;
        }
    }

    private Table Change(Func<Table, Table> change) => Change(t =>
    {
        var next = change(t);
        return (next, next);
    });

    /// <summary>What went wrong in work that nobody waits for. The log gets the type of the error only, because its message can quote what somebody said.</summary>
    private void Unobserved(Exception e) => Log.Instance.Error($"Work in the background of table {Tag} failed: {e.GetType().Name}");

    /// <summary>One of the page's words, in a language.</summary>
    private string Say(string key, string language) => _words[Languages.Of(language).Code][key];

    private async Task SitAsync()
    {
        var (id, client) = (ReactiveScope.UserId, ReactiveScope.ClientId);
        var (name, language, isLow) = (Rules.Clean(_nameDraft.Value, Rules.LongestName), _languageDraft.Value, _voiceDraft.Value == "low");
        var forgets = _forgets.GetValueOrDefault(id);
        var begun = _keeper.Now;
        var why = Rules.WhyNotSit(_table.Value, id, name);

        if (why == null && Keeper.NeedsCheck(name, _table.Value.Find(id)?.Name, await KnownAsync(id)))
        {
            why = await WhyNotTakeAsync(id, Costly.Names) ?? await CheckAsync(name) switch
            {
                Checked.Fine => null,
                Checked.Refused => "nameRefused",
                _ => "nameUnchecked",
            };
        }

        // "Delete my data" may have been pressed while the name was checked, here or at another table
        if (_forgets.GetValueOrDefault(id) != forgets || (why == null && await _keeper.WasForgottenSinceAsync(id, begun)))
        {
            return;
        }

        why ??= Change(t => (Rules.Sit(t, id, name, language, isLow), Rules.WhyNotSit(t, id, name)));
        _problem.SetFor(client, why);

        if (why != null)
        {
            return;
        }

        _since.TryAdd(id, begun);

        if (!await _keeper.KeepAsync(id, new Me(name, language, isLow, IsChecked: true), begun) || _forgets.GetValueOrDefault(id) != forgets)
        {
            // The deletion came while the person sat down, so they don't sit here either
            Forget(id);
            return;
        }

        _me.ClearFor(id);

        if (_table.Value.Lines.Count == 0)
        {
            // One welcome, also when two people sit down at once
            LetGuestsSpeak(id);
        }
    }

    /// <param name="withLines">Whether what the person said leaves the table with them.</param>
    private void Leave(string userId, bool withLines = false)
    {
        SaysNow(userId, null);

        if (!Change(t => Rules.Leave(withLines ? Rules.TakeBackAll(t, userId) : t, userId)).People.Any())
        {
            HushGuests();
        }
    }

    private async Task FreeSeatAsync(string userId)
    {
        var departure = new object();
        _departures[userId] = departure;
        await Task.Delay(SeatIsKept);

        // A person who came back and left again has the whole time from the later departure
        if (_departures.TryRemove(KeyValuePair.Create(userId, departure)) && app.Clients.All(c => c.UserId != userId))
        {
            Leave(userId);
        }
    }

    private void Invite(bool areHere)
    {
        HushGuests();
        Change(t => Rules.InviteGuests(t, areHere));

        if (areHere)
        {
            LetGuestsSpeak(ReactiveScope.UserId);
        }
    }
}
