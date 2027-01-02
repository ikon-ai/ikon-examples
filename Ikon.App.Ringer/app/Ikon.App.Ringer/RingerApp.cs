return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per table (?room=). The page gives itself a room before it connects (frontend-node/src/lib/ringer/room.ts), except to show a card
public record SessionIdentity(string? Room);

/// <param name="Card">The card that a shared link opens.</param>
public record ClientParameters(string? Card = null);

[App]
public partial class RingerApp(IApp<SessionIdentity, ClientParameters> app)
{
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#D4F25A",
        ["foreground"] = "#14160C",
        ["card"] = "#FFFFFF",
        ["muted"] = "#E9F8AE",
        ["muted-foreground"] = "#454C22",
        ["border"] = "#14160C",
        ["primary"] = "#14160C",
        ["primary-foreground"] = "#FFFFFF",
        ["destructive"] = "#A81E06",
        ["radius"] = "rounded-2xl",
        ["font-sans"] = "Instrument Sans",
        ["font-body"] = "Instrument Sans",
        ["font-heading"] = "Unbounded",
        ["text-primary"] = "#14160C",
        ["text-secondary"] = "#14160C",
        ["text-tertiary"] = "#454C22",
        ["text-quaternary"] = "#454C22",
    });

    /// <summary>An empty room is forgotten after this long. A phone that only reloads is back much sooner.</summary>
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(2);

    private readonly Lock _gate = new();

    // It knows which answer is whose, so a page gets only what its own view draws
    [ServerOnly]
    private readonly Reactive<Game> _game = new(new Game());

    private readonly Reactive<Cue> _cue = new(new Cue());
    private readonly Reactive<string> _language = new("en");

    /// <summary>Everyone with a page open, in the order they came. The first one is the host.</summary>
    [ServerOnly]
    private readonly ReactiveList<string> _here = new();

    /// <summary>Pages that are only a big screen for the others.</summary>
    [ServerOnly]
    private readonly ReactiveHashSet<int> _bigScreens = new();

    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string> _draft = new("");
    private readonly ClientReactive<string> _questionDraft = new("");
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool?> _hasSound = new(null);
    private readonly ClientReactive<string?> _busy = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    [ServerOnly]
    private readonly ClientReactive<Card?> _card = new(null);
    private readonly ClientReactive<int?> _cardGuess = new(null);

    /// <summary>An <see cref="Allowance"/> as the app's instances send it to each other. It follows the person to every table.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Games);

    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    private readonly Vacancy _vacancy = new(TimeProvider.System, ForgetAfter);
    private readonly Cards _cards = new(new Tree(app.Files.Private), TimeProvider.System);

    private Library _library = null!;

    // The game that is on. A new game cancels it
    private CancellationTokenSource _run = new();

    // The part of the game that is on. The host's Skip ends it
    private CancellationTokenSource _part = new();

    private bool InRoom => app.ClientParameters.Card == null;

    private string? HostId => _here.FirstOrDefault();

    private bool IsHost => ReactiveScope.UserId == HostId;

    private bool IsBigScreen => _bigScreens.Contains(ReactiveScope.ClientId);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in room {app.SessionIdentity.Room}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () => _library = Library.Read(
            await app.Files.Private.ReadTextAsync("questions.json"),
            await app.Files.Private.ReadTextAsync("lines.json"),
            await app.Files.Private.ReadTextAsync("writers.json"),
            await app.Files.Private.ReadTextAsync("ready.json")));

        app.OnClientJoined(async (context, parameters) =>
        {
            if (parameters.Card is { } card)
            {
                _card.SetFor(context.ClientSessionId, await _cards.OpenAsync(card));
                return;
            }

            Arrive(context.UserId, context.Locale);
        });

        app.OnClientLeft(async context =>
        {
            _bigScreens.Remove(context.ClientSessionId);

            if (app.Clients.All(c => c.UserId != context.UserId))
            {
                _here.Remove(context.UserId);
                Change(g => Rules.Leave(g, context.UserId));
            }

            if (_here.Count == 0)
            {
                ForgetWhenEmptyAsync().ObserveInBackground();
            }
        });

        UI.Root([Page.Default], content: Render);
    }

    private static string NewId() => RandomNumberGenerator.GetHexString(24, lowercase: true);

    private static bool Coin() => RandomNumberGenerator.GetInt32(2) == 0;

    private void Arrive(string userId, string locale)
    {
        _vacancy.Arrive();

        lock (_gate)
        {
            if (_here.Count == 0)
            {
                _language.Value = Languages.OfLocale(locale).Code;
            }

            if (!_here.Contains(userId))
            {
                _here.Add(userId);
            }

            if (_game.Value is { Phase: Phase.Open, Duels.Count: 0 })
            {
                var duels = _library.Duels.Select(d => d with { IsRealFirst = Coin() }).ToArray();
                Random.Shared.Shuffle(duels);
                Change(g => g with { Duels = duels });
            }

            // A friend is here, so the practice is over
            if (_here.Count > 1 && _game.Value.Phase == Phase.Open)
            {
                ToLobby();
            }
        }
    }

    private void ToLobby() => Change(g => g.Phase == Phase.Open ? g with { Phase = Phase.Lobby, Duels = [], DuelIndex = 0, Beat = Beat.Guess } : g);

    /// <summary>Everything the Ringer has read goes when everybody has left.</summary>
    private async Task ForgetWhenEmptyAsync()
    {
        if (!await _vacancy.LastsAsync())
        {
            return;
        }

        lock (_gate)
        {
            if (_here.Count == 0)
            {
                EndRun();
                _game.Value = new Game();
            }
        }
    }

    /// <summary>Ends the game that is on. Called with the gate held.</summary>
    /// <returns>What ends the next one.</returns>
    private CancellationToken EndRun()
    {
        _run.Cancel();
        _run = new CancellationTokenSource();
        return _run.Token;
    }

    /// <summary>People press at the same moment, so every change to the game goes through here.</summary>
    private Game Change(Func<Game, Game> change)
    {
        lock (_gate)
        {
            return _game.Value = change(_game.Value);
        }
    }

    /// <summary>A change by the game that is running. A game that was ended must not change the one after it.</summary>
    /// <exception cref="OperationCanceledException">This game has been ended.</exception>
    private Game Change(CancellationToken stop, Func<Game, Game> change)
    {
        lock (_gate)
        {
            stop.ThrowIfCancellationRequested();
            return Change(change);
        }
    }

    /// <summary>A person's own action: refused with the reason of the rule, or done.</summary>
    private Game Act(Func<Game, string?> whyNot, Func<Game, Game> act)
    {
        lock (_gate)
        {
            return whyNot(_game.Value) is { } reason ? throw new UserException(reason) : Change(act);
        }
    }

    /// <summary>The people who are connected now.</summary>
    private HashSet<string> Present()
    {
        var connected = app.Clients.ConnectedIds.ToHashSet();
        return [.. app.Clients.Where(c => connected.Contains(c.SessionId)).Select(c => c.UserId)];
    }

    private void OnlyHost()
    {
        if (!IsHost)
        {
            throw new UserException("Only the host can do that.");
        }
    }

    /// <summary>One slow action at a time on a page, with its button busy meanwhile.</summary>
    private async Task WhileBusyAsync(string what, Func<Task> act)
    {
        var client = ReactiveScope.ClientId;

        if (_busy.Value != null)
        {
            return;
        }

        _busy.Value = what;

        try
        {
            await act();
            _problem.SetFor(client, null);
        }
        finally
        {
            _busy.SetFor(client, null);
        }
    }
}
