return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per crew (?room=). The page gives itself a room when its address has none (frontend-node/src/room.ts).
public record SessionIdentity(string? Room);

/// <param name="Replay">A finished job that somebody shared.</param>
public record ClientParameters(string? Replay = null);

[App]
public partial class InsideJobApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#FFF1DE",
        ["foreground"] = "#2A2036",
        ["card"] = "#FFF1DE",
        ["card-foreground"] = "#2A2036",
        ["muted"] = "#F6DFC3",
        ["muted-foreground"] = "#6B5A66",
        ["border"] = "#E6CBAA",
        ["bg-primary"] = "#FFF1DE",
        ["bg-secondary"] = "#F6DFC3",
        ["bg-tertiary"] = "#F6DFC3",
        ["bg-tertiary-hover"] = "#EFD2AE",
        ["bg-transparent-hover"] = "#F6DFC3",
        ["primary"] = "#0F7B5A",
        ["primary-foreground"] = "#FFFFFF",
        ["destructive"] = "#B23A2E",
        ["font-sans"] = "Outfit",
        ["font-body"] = "Outfit",
        ["font-heading"] = "Outfit",
        ["text-primary"] = "#2A2036",
        ["text-secondary"] = "#2A2036",
        ["text-tertiary"] = "#6B5A66",
        ["text-quaternary"] = "#6B5A66",
    });

    private Audio Audio { get; } = new(app);

    private readonly Lock _gate = new();
    private readonly Reactive<ImmutableList<Person>> _people = new([]);

    // What a screen draws of the job. What moves goes by messages (schema/)
    private readonly Reactive<Scene> _scene = new(new Scene(1, Buildings.All[0]));

    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<bool> _quiet = new(false);
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<ImmutableList<Blueprint>> _made = new([]);

    /// <summary>What somebody has kept from earlier nights, by page.</summary>
    private readonly ConcurrentDictionary<int, (string UserId, Keepsakes Keepsakes)> _kept = new();

    private string Room => app.SessionIdentity.Room ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in room {Room}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnClientJoined(async (context, parameters) =>
        {
            if (Room.Length == 0)
            {
                // A page that connected before it could name its own room
                var room = Guid.NewGuid().ToString("n")[..10];
                await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room, replay = parameters.Replay }), context.ClientSessionId);
                return;
            }

            await JoinAsync(context);

            if (parameters.Replay is { Length: > 0 } replay)
            {
                await OpenReplayAsync(context.ClientSessionId, context.UserId, replay);
            }
        });

        app.OnStarting(async () => SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { }));
        app.OnClientLeft(async context => Leave(context.ClientSessionId));
        ListenToPlayers();

        UI.Root([Page.Default], content: Render);
    }

    private async Task JoinAsync(Context context)
    {
        var (client, userId) = (context.ClientSessionId, context.UserId);
        var kept = Keepsakes.None;

        try
        {
            await _used.LoadForAsync(userId);
            kept = await _keeper.ReadAsync(userId);
        }
        catch (Exception e)
        {
            // Somebody whose past can't be read plays as a stranger
            Log.Instance.Warning($"The keepsakes of {Keeper.FolderOf(userId)} could not be read: {e.Message}");
        }

        // A page that was closed or loaded again meanwhile would stay in the crew for good, and might be its sneaker
        if (app.Clients.All(c => c.SessionId != client))
        {
            return;
        }

        _kept[client] = (userId, kept);

        lock (_gate)
        {
            var people = _people.Value.RemoveAll(p => p.Id == client);
            _people.Value = Crew.Share([.. people, new Person(client, kept.ShownName.Length > 0 ? kept.ShownName : Crew.FreeName(people), Role.None)]);
        }

        _nameDraft.SetFor(client, _people.Value.Find(p => p.Id == client)?.Name ?? "");
        _made.SetFor(client, [.. kept.Made]);

        if (kept.Name.Length > 0 && !kept.IsNameChecked)
        {
            CheckKeptNameAsync(client, userId, kept.Name).ObserveInBackground();
        }
        else if (!kept.IsEmpty && kept.UsedOn != Today)
        {
            KeepAsync(client, DateTimeOffset.UtcNow, k => k with { UsedOn = Today }).ObserveInBackground();
        }
    }

    private void Leave(int client)
    {
        _kept.TryRemove(client, out _);
        _opened.TryRemove(client, out _);

        lock (_gate)
        {
            _people.Value = Crew.Share(_people.Value.RemoveAll(p => p.Id == client));
        }
    }

    private Person? Find(int client) => _people.Value.Find(p => p.Id == client);

    private int Sneaker => _people.Value.Find(p => p.Role == Role.Sneaker)?.Id ?? 0;

    private int[] With(Role role) => [.. _people.Value.Where(p => p.Role.HasFlag(role)).Select(p => p.Id)];

    /// <summary>Somebody in the crew takes over as the sneaker, and the job begins again.</summary>
    private void BecomeSneaker()
    {
        var me = ReactiveScope.ClientId;

        if (WhyNotBecomeSneaker() is { } reason)
        {
            throw new UserException(reason);
        }

        lock (_gate)
        {
            _people.Value = Crew.Share([.. _people.Value.Where(p => p.Id == me), .. _people.Value.Where(p => p.Id != me)]);
        }

        Begin(_scene.Value.Blueprint);
    }

    private string? WhyNotBecomeSneaker() => _scene.Value.HasBegun && !_scene.Value.IsOver ? "The job is under way." : null;
}
