return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per workshop that friends share (?room=). Without a room, one instance serves everybody who shapes alone.
public record SessionIdentity(string? Room);

/// <param name="Piece">The finished piece a shared link shows.</param>
/// <param name="Invite">Any value opens the page with the link for friends.</param>
public record ClientParameters(string? Piece = null, string? Invite = null);

[App]
[PersonalData("airhands_piece", "user_id")]
[PersonalData("airhands_used", "user_id")]
public partial class AirhandsApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 9;
    private static readonly TimeSpan BeatEvery = TimeSpan.FromMilliseconds(33);

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#15132E",
        ["foreground"] = "#FFF4E0",
        ["card"] = "#241E47",
        ["muted"] = "#2E2757",
        ["muted-foreground"] = "#C3BAE6",
        ["border"] = "#40377A",
        ["primary"] = "#FF7A1A",
        ["primary-foreground"] = "#1B1030",
        ["font-sans"] = "Outfit",
        ["font-body"] = "Outfit",
        ["font-heading"] = "Unbounded",
        ["text-primary"] = "#FFF4E0",
        ["text-secondary"] = "#FFF4E0",
        ["text-tertiary"] = "#C3BAE6",
        ["text-quaternary"] = "#C3BAE6",
        ["radius"] = "rounded-2xl",
    });

    private Audio Audio { get; } = new(app);

    /// <summary>What one page is looking at besides the bench.</summary>
    private sealed class Seen
    {
        public string Scene { get; set; } = "bench";
        public IReadOnlyList<Piece> Shelf { get; set; } = [];
        public Piece? Picked { get; set; }
        public bool IsMenuOpen { get; set; }
    }

    private readonly ConcurrentDictionary<int, Studio> _studios = new();
    private readonly ConcurrentDictionary<int, Seen> _pages = new();
    // A person's shelf is theirs alone
    [ServerOnly]
    private readonly ClientReactive<AirhandsNodes.Workshop?> _shop = new(null);
    private readonly UserReactive<bool> _isMuted = new(false);
    // The day's presses of the talk button are used up, so the bar has no microphone
    private readonly UserReactive<bool> _isTalkedOut = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isForgetting = new(false);
    private readonly ClientReactive<bool> _isDeleting = new(false);
    private readonly ClientReactive<string?> _problem = new(null);

    // The one workshop of a room, made for the first person who comes
    private readonly Lock _opening = new();
    private Studio? _shared;

    private bool InRoom => app.SessionIdentity.Room is { Length: > 0 };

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

        app.OnStarting(async () =>
        {
            await CreateTablesAsync();
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            // The engine that runs the rules of the glass takes a moment the first time, so it is started now and not when the first person comes
            Task.Run(() => new Lump()).ObserveInBackground();
            Task.Run(BeatAsync).ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context.ClientSessionId, context.UserId, parameters));

        app.OnClientLeft(async context => Depart(context.ClientSessionId));

        app.OnMessage<HandsInput>(async (input, client) => ShapeGlass(client, input));

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(int client, string userId, ClientParameters parameters)
    {
        var page = _pages[client] = new Seen();
        Studio studio;

        lock (_opening)
        {
            studio = InRoom ? _shared ??= new Studio() : new Studio();
        }

        studio.Join(client, userId, DateTimeOffset.UtcNow);
        LoadTalkAsync(userId).ObserveInBackground();
        _studios[client] = studio;
        _isInviting.SetFor(client, InRoom && parameters.Invite is { Length: > 0 });

        if (parameters.Piece is { Length: > 0 and <= 40 } shared)
        {
            await VisitAsync(client, page, shared);
        }

        // The page may have closed during the wait above, and then its person must not stay in the workshop
        if (app.Clients.All(c => c.SessionId != client))
        {
            Depart(client);
            return;
        }

        Show(studio);
    }

    private void Depart(int client)
    {
        _pages.TryRemove(client, out _);

        if (_studios.TryRemove(client, out var studio))
        {
            studio.Leave(client);
            Show(studio);
        }
    }

    private Studio StudioOf(int client) => _studios.TryGetValue(client, out var studio) ? studio : throw new UserException("You are not in the workshop. Reload the page.");

    private Seen PageOf(int client) => _pages.TryGetValue(client, out var page) ? page : throw new UserException("You are not in the workshop. Reload the page.");

    /// <summary>Shows everybody in a workshop what it is like now.</summary>
    private void Show(Studio studio)
    {
        var people = studio.People;
        var round = studio.Round;
        var results = round.Stage == RoundStage.Shown ? ResultsOf(studio, round) : [];
        var endsIn = round.Stage == RoundStage.Shaping ? (int)Math.Max(0, (round.EndsAt - DateTimeOffset.UtcNow).TotalMilliseconds) : 0;
        var (line, lineNo) = studio.Line;

        foreach (var person in people)
        {
            if (!_pages.TryGetValue(person.Client, out var page))
            {
                continue;
            }

            var isAway = page.Scene != "bench";
            var scene = isAway ? page.Scene : round.Stage == RoundStage.Shown ? "results" : "bench";
            var exhibits = scene switch
            {
                "shelf" => [.. page.Shelf.Select(p => ExhibitOf(p))],
                "piece" or "visit" when page.Picked != null => [ExhibitOf(page.Picked)],
                "results" => results,
                _ => (IReadOnlyList<AirhandsNodes.Exhibit>)[],
            };
            _shop.SetFor(person.Client, new AirhandsNodes.Workshop(
                scene, person.Seat, [.. people.Where(p => p.Seat >= 0).Select(p => p.Seat)], studio.LumpOf(person), FinishRules.ToJson(studio.Finish), studio.FinishNo,
                isAway ? "none" : round.Stage.ToString().ToLowerInvariant(), round.Subject, endsIn, exhibits, isAway ? "" : line, lineNo, _isMuted.ValueFor(person.UserId), page.IsMenuOpen));
        }
    }

    private static AirhandsNodes.Exhibit ExhibitOf(Piece piece) =>
        new(piece.Id, Convert.ToBase64String(piece.Shape.ToBytes(withHeat: false)), FinishRules.ToJson(piece.Finish), piece.Finish.Name.Length > 0 ? piece.Finish.Name : Words.PlainName, "", -1, false);

    private string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);

    /// <summary>Opens the link for friends. Somebody who shapes alone moves to a workshop with a link first.</summary>
    private async Task InviteAsync()
    {
        if (InRoom)
        {
            _isInviting.Value = true;
            return;
        }

        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId(), invite = 1 }));
    }

    private async Task MuteAsync(bool isMuted)
    {
        _isMuted.Value = isMuted;
        Show(StudioOf(ReactiveScope.ClientId));
    }
}
