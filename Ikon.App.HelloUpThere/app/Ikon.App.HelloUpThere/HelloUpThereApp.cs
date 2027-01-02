return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per world that friends share (?world=). Without it, one instance serves everybody who is alone with a world of their own.
public record SessionIdentity(string? World);

/// <param name="Invite">Any value opens the page with the link for friends.</param>
/// <param name="Lost">Any value says that the world of a link is gone.</param>
/// <param name="Fresh">Any value says that the person was forgotten where they were.</param>
public record ClientParameters(string? Invite = null, string? Lost = null, string? Fresh = null);

[App]
[PersonalData("sky_world", "owner_id")]
[PersonalData("sky_visitor", "user_id")]
[PersonalData("sky_used", "user_id")]
public partial class HelloUpThereApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#A9DCE3",
        ["foreground"] = "#2C1B3D",
        ["card"] = "#FFFAF3",
        ["muted"] = "#EFE6DF",
        ["muted-foreground"] = "#6A5878",
        ["border"] = "#DDCFD3",
        ["primary"] = "#2C1B3D",
        ["primary-foreground"] = "#FFFAF3",
        ["font-sans"] = "Gabarito",
        ["font-body"] = "Gabarito",
        ["font-heading"] = "Gabarito",
        ["text-primary"] = "#2C1B3D",
        ["text-secondary"] = "#2C1B3D",
        ["text-tertiary"] = "#6A5878",
        ["text-quaternary"] = "#6A5878",
    });

    private Audio Audio { get; } = new(app);

    private readonly ConcurrentDictionary<string, LiveWorld> _worlds = new();
    private readonly ConcurrentDictionary<int, LiveWorld> _whereIs = new();
    private readonly SemaphoreSlim _opening = new(1, 1);

    // It holds what the people remember of what was said to them, which is for nobody's own programs
    [ServerOnly]
    private readonly ClientReactive<Shown?> _shown = new(null);
    private readonly UserReactive<string> _name = new("");
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string?> _nameProblem = new(null);
    private readonly ClientReactive<Sheet> _sheet = new(Sheet.None);
    private readonly ClientReactive<string?> _problem = new(null);

    /// <summary>The dialog that is open.</summary>
    private enum Sheet { None, Story, Name, Invite, About, Forget }

    private bool IsShared => app.SessionIdentity.World is { Length: > 0 };

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed at {(IsShared ? $"shared world {app.SessionIdentity.World}" : "a world of one")}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        UI.Language = "en";

        app.OnStarting(async () =>
        {
            await CreateTablesAsync();
            void Look() => KeepAllAsync().ObserveInBackground();
            SomebodyForgotten.Subscribe(Look, onMissed: Look);
            Task.Run(TurnAsync).ObserveInBackground();
        });

        app.OnStopping(async () => await KeepAllAsync());
        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context.ClientSessionId, context.UserId, parameters));
        app.OnClientLeft(async context => await LeaveAsync(context.ClientSessionId));

        app.OnMessage<SkyReach>(async (reach, client) =>
        {
            if (_whereIs.TryGetValue(client, out var live))
            {
                Touch(live, client, reach);
            }
        });

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(int client, string userId, ClientParameters parameters)
    {
        if (parameters.Lost is { Length: > 0 })
        {
            _problem.SetFor(client, "That world isn't there any more. This one is yours.");
        }
        else if (parameters.Fresh is { Length: > 0 })
        {
            _problem.SetFor(client, "Nobody down there remembers you now. This world is yours.");
        }

        var naming = LoadNameAsync(userId);
        LiveWorld? live;
        God god;

        // Whoever leaves takes a world off the list under the same lock, so nobody joins one that has just been put away
        await _opening.WaitAsync();

        try
        {
            live = await WorldForAsync(client, userId);
            await naming;

            if (live == null)
            {
                return;
            }

            _nameDraft.SetFor(client, _name.ValueFor(userId));
            god = live.Join(client, KeyOf(userId), _name.ValueFor(userId));
            _whereIs[client] = live;
        }
        finally
        {
            _opening.Release();
        }

        // The page may have been closed meanwhile, and then nobody else takes it out of the world
        if (app.Clients[client] == null)
        {
            await LeaveAsync(client);
            return;
        }

        if (IsShared && parameters.Invite is { Length: > 0 })
        {
            _sheet.SetFor(client, Sheet.Invite);
        }

        Show(live);

        if (live.TakeNews() is { } news)
        {
            Task.Run(() => TellNewsAsync(live, god, news)).ObserveInBackground();
        }
    }

    /// <summary>The world that this window looks at, or null when the window is on its way to another address. Runs while <see cref="_opening"/> is held.</summary>
    private async Task<LiveWorld?> WorldForAsync(int client, string userId)
    {
        try
        {
            var found = IsShared ? await FindWorldAsync(app.SessionIdentity.World!) : await FindWorldOfAsync(userId);

            if (IsShared && found == null)
            {
                ClientFunctions.NavigateToAsync(app.JoinUrl(new { lost = 1 }), client).ObserveInBackground();
                return null;
            }

            if (!IsShared && found is { IsShared: true })
            {
                ClientFunctions.NavigateToAsync(app.JoinUrl(new { world = found.Id }), client).ObserveInBackground();
                return null;
            }

            if (found != null)
            {
                return _worlds.GetOrAdd(found.Id, _ => Open(found));
            }

            var id = NewId();
            var world = Genesis.Make(RandomNumberGenerator.GetInt32(1, 1_000_000));
            await AddWorldAsync(id, userId, world);
            return _worlds.GetOrAdd(id, _ => Start(new LiveWorld(id, KeyOf(userId), world)));
        }
        catch (Exception e)
        {
            // A world that is only for now is better than an empty page
            Log.Instance.Error($"The world of user {userId} could not be opened, so they got one that is not kept: {e}");
            _problem.SetFor(client, "Your world could not be opened, so this is a temporary one. It won't be saved.");
            var id = $"loose-{client}";
            return _worlds.GetOrAdd(id, _ => Start(new LiveWorld(id, "", Genesis.Make(client + 1)) { IsKept = false }));
        }
    }

    private LiveWorld Open(KeptWorld kept)
    {
        Names.DropUnchecked(kept.World);
        var news = Away.Pass(kept.World, kept.Away);
        return Start(new LiveWorld(kept.Id, kept.OwnerKey, kept.World) { News = kept.Away > Away.Short ? news : null });
    }

    private LiveWorld Start(LiveWorld live)
    {
        Task.Run(() => SpeakLinesAsync(live)).ObserveInBackground();
        return live;
    }

    private async Task LeaveAsync(int client)
    {
        if (!_whereIs.TryRemove(client, out var live))
        {
            return;
        }

        live.Leave(client);
        Show(live);

        if (live.IsWatched)
        {
            return;
        }

        // Whoever comes now waits until the world is written down, and doesn't read the copy from before
        await _opening.WaitAsync();

        try
        {
            if (live.IsWatched)
            {
                return;
            }

            await KeepAsync(live);

            if (_worlds.TryRemove(live.Id, out _))
            {
                live.Close();
            }
        }
        finally
        {
            _opening.Release();
        }
    }

    /// <summary>Turns every world that somebody looks at, five times a second.</summary>
    private async Task TurnAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(LiveWorld.Beat));

        for (var beat = 0; await timer.WaitForNextTickAsync(app.StoppingToken); beat++)
        {
            foreach (var live in _worlds.Values.Where(w => w.IsWatched))
            {
                try
                {
                    await TurnAsync(live, beat);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Log.Instance.Error($"World {live.Id} could not be updated: {e}");
                }
            }
        }
    }

    private async Task TurnAsync(LiveWorld live, int beat)
    {
        var cues = live.Turn();
        var clients = live.Clients;
        await app.SendMessageAsync(live.Where(), clients);

        foreach (var cue in cues)
        {
            await PlayAsync(live, cue, clients);
        }

        if (beat % 3 == 0 && live.ThingsIfChanged() is { } things)
        {
            await app.SendMessageAsync(things, clients);
        }

        if (beat % 5 == 0)
        {
            Think(live);
            Show(live);
        }

        if (beat % 150 == 149)
        {
            Task.Run(() => KeepAsync(live)).ObserveInBackground();
        }
    }

    private void Touch(LiveWorld live, int client, SkyReach reach)
    {
        if (live.Touch(client, reach) is { } refusal)
        {
            _problem.SetFor(client, refusal);
        }

        if ((Reach)reach.Kind == Reach.Open)
        {
            Task.Run(() => ShowAllAsync(live, client)).ObserveInBackground();
        }
        else if ((Reach)reach.Kind == Reach.Awake)
        {
            Task.Run(() => RepeatAsync(live)).ObserveInBackground();
        }
    }

    /// <summary>What a window needs that has just opened: everything that stands there, and what somebody is asking for.</summary>
    private async Task ShowAllAsync(LiveWorld live, int client)
    {
        await app.SendMessageAsync(live.Things(), [client]);

        if (live.Read(w => w.Prayer is { Words.Length: > 0 } p ? new SkyCue { Kind = (int)CueKind.Say, Who = p.Who, Color = -1, Words = p.Words, Seconds = 3, Asks = true } : null) is { } asking)
        {
            await app.SendMessageAsync(asking, [client]);
        }
    }

    /// <summary>Shows everybody at a world what it is like now, if that changed.</summary>
    private void Show(LiveWorld live)
    {
        foreach (var client in live.Clients)
        {
            var next = live.ShownTo(client);

            if (!Equals(_shown.ValueFor(client)?.Signature, next.Signature))
            {
                _shown.SetFor(client, next);
            }
        }
    }

    private LiveWorld Here => _whereIs.TryGetValue(ReactiveScope.ClientId, out var live) ? live : throw new UserException("The world hasn't opened yet. Reload the page.");

    /// <summary>Opens the link for friends. A world that was for one moves to an address of its own first.</summary>
    private async Task InviteAsync()
    {
        if (IsShared)
        {
            _sheet.Value = Sheet.Invite;
            return;
        }

        var live = Here;

        if (!live.IsKept)
        {
            throw new UserException("This world is temporary and can't be shared. Reload the page to get your own world.");
        }

        // The other instance reads the world as soon as somebody arrives there, and this one must not write over it later
        await KeepAsync(live);
        live.IsKept = false;
        var hasMoved = false;

        try
        {
            await ShareWorldAsync(live.Id);

            foreach (var client in live.Clients)
            {
                hasMoved |= await MoveAsync(live, client, isInviting: client == ReactiveScope.ClientId);
            }
        }
        finally
        {
            // Everybody is still here, so it goes on being kept here
            live.IsKept = !hasMoved;
        }

        if (!hasMoved)
        {
            throw new UserException("That didn't work. Try again.");
        }
    }

    private async Task<bool> MoveAsync(LiveWorld live, int client, bool isInviting)
    {
        try
        {
            await ClientFunctions.NavigateToAsync(isInviting ? app.JoinUrl(new { world = live.Id, invite = 1 }) : app.JoinUrl(new { world = live.Id }), client);
            return true;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Window {client} could not be sent to shared world {live.Id}: {e.Message}");
            _problem.SetFor(client, "This world has moved. Reload the page.");
            return false;
        }
    }

    private static string NewId() => RandomNumberGenerator.GetString(Letters, 10);

    /// <summary>The world is stored without the ids of its gods. This is what it knows them by.</summary>
    private static string KeyOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"sky:{userId}")))[..20];
}
