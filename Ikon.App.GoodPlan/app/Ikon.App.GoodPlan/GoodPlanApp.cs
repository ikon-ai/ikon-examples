return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per game (?room=). The page gives itself a room before it connects (frontend-node/src/lib/comic/room.ts), except to show an album
public record SessionIdentity(string? Room);

/// <param name="Album">The album that a shared link opens.</param>
public record ClientParameters(string? Album = null);

[App]
public partial class GoodPlanApp(IApp<SessionIdentity, ClientParameters> app)
{
    /// <summary>Who a person plays as. The name has been checked, or came with the character.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Me(string Name, string Look, string Path, string Url)
    {
        // Not a second constructor, with which the stored value could no longer be read
        public static Me Of(string name, Hero hero) => new(name, hero.Look, hero.Path, hero.Url);

        public Hero Hero() => new(Look, Path, Url);
    }

    /// <summary>An album in a person's own list.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Poster(string Id, string Title, string Picture);

    [Ikon.Teleport.Teleport]
    public sealed partial record Posters(List<Poster> All);

    /// <summary>An <see cref="Allowance"/> as the app's instances send it to each other.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Comics, int Troubles, int Heroes);

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#FFC93F",
        ["foreground"] = "#1C1720",
        ["card"] = "#FFFCF3",
        ["muted"] = "#FFE5A0",
        ["muted-foreground"] = "#5C4A1E",
        ["border"] = "#1C1720",
        ["primary"] = "#D8341D",
        ["primary-foreground"] = "#FFFCF3",
        ["destructive"] = "#A32012",
        ["radius"] = "rounded-xl",
        ["font-sans"] = "Grandstander",
        ["font-body"] = "Grandstander",
        ["font-heading"] = "Grandstander",
        ["text-primary"] = "#1C1720",
        ["text-secondary"] = "#1C1720",
        ["text-tertiary"] = "#5C4A1E",
        ["text-quaternary"] = "#5C4A1E",
    });

    private readonly Lock _gate = new();

    // It knows the user ids of everybody, so a page gets only what its own view draws
    [ServerOnly]
    private readonly Reactive<Game> _game = new(new Game(new Situation("", "")));
    private readonly Reactive<Beat> _beat = new(new Beat());
    private readonly Reactive<Cue> _cue = new(new Cue());
    private readonly Reactive<string> _language = new("en");

    /// <summary>The album of the game that is on. A new game gets a new one.</summary>
    private readonly Reactive<string> _albumId = new(NewId());
    private DateTimeOffset _albumFrom = DateTimeOffset.UtcNow;

    /// <summary>Everyone with a page open, in the order they came. The first one is the host.</summary>
    [ServerOnly]
    private readonly ReactiveList<string> _here = new();

    /// <summary>Pages that are only a big screen for the others. Nobody waits for a plan from them.</summary>
    private readonly ReactiveHashSet<int> _bigScreens = new();

    // Kept from one room to the next, so these can't belong to the instance
    private readonly PersistentGlobalUserReactive<Me?> _me = new(null);
    private readonly PersistentGlobalUserReactive<Posters> _posters = new(new Posters([]));

    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    [ServerOnly]
    private readonly ClientReactive<Album?> _album = new(null);
    private readonly ClientReactive<string> _planDraft = new("");
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string> _lookDraft = new("");
    private readonly ClientReactive<string> _troubleDraft = new("");
    private readonly ClientReactive<bool> _isCasting = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool?> _hasSound = new(null);
    private readonly ClientReactive<string?> _busy = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    private Situations _situations = new(new Dictionary<string, IReadOnlyDictionary<string, string>>());

    // The game that is on. A new game cancels it
    private CancellationTokenSource _run = new();

    // The part of the show that is on. The host's Skip ends it
    private CancellationTokenSource _part = new();

    private bool InRoom => app.ClientParameters.Album == null;

    private string? HostId => _here.FirstOrDefault();

    private bool IsHost => ReactiveScope.UserId == HostId;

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

        app.OnStarting(async () => _situations = Situations.Read(await app.Files.Public.ReadTextAsync(Situations.File)));

        app.OnClientJoined(async (context, parameters) =>
        {
            if (parameters.Album is { } album)
            {
                _album.SetFor(context.ClientSessionId, await OpenAlbumAsync(album));
                return;
            }

            await Task.WhenAll(_me.LoadForAsync(context.UserId), _posters.LoadForAsync(context.UserId), _used.LoadForAsync(context.UserId));
            Arrive(context.UserId, context.Locale);
            TidyShelfAsync(context.UserId).ObserveInBackground();
            _nameDraft.SetFor(context.ClientSessionId, _me.ValueFor(context.UserId)!.Name);
        });

        app.OnClientLeft(async context =>
        {
            _bigScreens.Remove(context.ClientSessionId);

            if (app.Clients.All(c => c.UserId != context.UserId))
            {
                _here.Remove(context.UserId);
                GoOnIfEveryoneIsIn();
            }
        });

        UI.Root([Page.Default], content: Render);
    }

    private static string NewId() => RandomNumberGenerator.GetHexString(24, lowercase: true);

    private void Arrive(string userId, string locale)
    {
        lock (_gate)
        {
            if (_game.Value.Situation.Id.Length == 0)
            {
                _language.Value = Languages.OfLocale(locale).Code;
                _game.Value = new Game(_situations.Pick([], _language.Value, Random.Shared));
            }

            if (_me.ValueFor(userId) == null)
            {
                _me.SetFor(userId, Newcomer());
            }

            if (!_here.Contains(userId))
            {
                _here.Add(userId);
            }
        }
    }

    private Me Newcomer()
    {
        var member = Cast.Pick([.. _here.Select(id => _me.ValueFor(id)?.Path).OfType<string>()], Random.Shared);
        return Me.Of(member.Name, member.Hero);
    }

    /// <summary>Counts something that costs money.</summary>
    /// <exception cref="UserException">The person has had enough of it today.</exception>
    private void Use(Func<Allowance, string?> whyNot, Func<Allowance, Allowance> use)
    {
        var used = _used.Value ?? new Used(0, 0, 0, 0);
        var now = new Allowance(DateOnly.FromDayNumber(used.Day), used.Comics, used.Troubles, used.Heroes).On(DateOnly.FromDateTime(DateTime.UtcNow));

        if (whyNot(now) is { } reason)
        {
            throw new UserException(reason);
        }

        now = use(now);
        _used.Value = new Used(now.Day.DayNumber, now.Comics, now.Troubles, now.Heroes);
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

    /// <summary>The people who can play now: connected, and not only a big screen.</summary>
    private HashSet<string> Playing()
    {
        var connected = app.Clients.ConnectedIds.ToHashSet();
        return [.. app.Clients.Where(c => connected.Contains(c.SessionId) && !_bigScreens.Contains(c.SessionId) && _here.Contains(c.UserId)).Select(c => c.UserId)];
    }

    private void OnlyHost()
    {
        if (!IsHost)
        {
            throw new UserException("Only the host can do that.");
        }
    }

    /// <summary>Plays a sound, and says something if there is a voice for it, on the pages with sound.</summary>
    private void Play(Sound sound, string voice = "") => _cue.Value = new Cue(sound, voice, _cue.Value.Number + 1);
}
