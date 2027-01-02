return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per room that friends share (?room=). Without a room, one instance serves everybody who plays alone.
public record SessionIdentity(string? Room);

/// <param name="Stage">Any value makes this the big screen of its room.</param>
/// <param name="Corner">Any value makes this phone the voice of a corner on the big screen.</param>
/// <param name="Vs">A fighter that somebody has shared, to wrestle against.</param>
public record ClientParameters(string? Stage = null, string? Corner = null, string? Vs = null);

[App]
[PersonalData("cornerman_coach", "user_id")]
[PersonalData("cornerman_fighter", "user_id")]
[PersonalData("cornerman_used", "user_id")]
public partial class CornermanApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 9;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#FFF8F0",
        ["foreground"] = "#1F1147",
        ["card"] = "#FFFFFF",
        ["muted"] = "#FBE8DF",
        ["muted-foreground"] = "#5E4F7E",
        ["border"] = "#E9D3CC",
        ["primary"] = "#1F1147",
        ["primary-foreground"] = "#FFF8F0",
        ["font-sans"] = "Rubik",
        ["font-body"] = "Rubik",
        ["font-heading"] = "Bagel Fat One",
        ["text-primary"] = "#1F1147",
        ["text-secondary"] = "#1F1147",
        ["text-tertiary"] = "#5E4F7E",
        ["text-quaternary"] = "#5E4F7E",
    });

    private Audio Audio { get; } = new(app);

    /// <summary>What a page knows about its ring besides what moves.</summary>
    private sealed record HallView(int Number, Phase Phase, int Winner, IReadOnlyList<CornerView> Corners);

    /// <summary>What belongs to a person: their name, the language they shout in, and their fighters.</summary>
    /// <param name="Kind">The fighter who goes into the ring.</param>
    private sealed record Coach(string Name, string Language, bool IsMuted, string Kind, IReadOnlyDictionary<string, Fighter> Fighters)
    {
        public static Coach New { get; } = new("", "", false, Cast.All[0].Kind, new Dictionary<string, Fighter>());

        public Fighter Fighter => FighterOf(Kind);

        public Fighter FighterOf(string kind) => Fighters.GetValueOrDefault(kind) ?? new Fighter("", kind, Cast.Of(kind).Name, Career.New);
    }

    private readonly ConcurrentDictionary<int, Hall> _halls = new();

    // Pages could otherwise ask for these by name, and they hold what a coach and a fighter have said to each other
    [ServerOnly]
    private readonly ClientReactive<HallView?> _view = new(null);

    [ServerOnly]
    private readonly UserReactive<Coach> _coach = new(Coach.New);
    private readonly ClientReactive<string?> _problem = new(null);

    private readonly Hall _shared = new();

    private bool InRoom => app.SessionIdentity.Room is { Length: > 0 };

    private string Place => InRoom ? $"room {app.SessionIdentity.Room}" : "the hall for one";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in {Place}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            await CreateTablesAsync();
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            Task.Run(RunBoutsAsync).ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        app.OnMessage<CoachInput>(async (input, client) => Press(client, input));
        ListenToMicrophones();
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        var coach = await LoadCoachAsync(context.UserId);
        var language = coach.Language is { Length: > 0 } chosen ? Languages.Of(chosen) : Languages.ForLocale(context.Locale);
        await PackAsync(language);
        var hall = InRoom ? _shared : new Hall();
        var challenger = parameters.Vs is { Length: > 0 and <= 40 } id ? await LoadChallengerAsync(client, id) : null;

        // The page may have been closed while the database was slow, and nobody else would ever get its corner
        if (app.Clients[client] == null)
        {
            return;
        }

        hall.Challenger ??= challenger;

        _halls[client] = hall;
        Join(hall, client, context.UserId, language, IsStage(parameters));
        Show(hall);

        if (IsStage(parameters) || IsPhone(parameters))
        {
            KeepAwakeAsync(client).ObserveInBackground();
        }
    }

    /// <summary>Gives somebody the first free corner. Who finds none is in the crowd.</summary>
    private void Join(Hall hall, int client, string userId, Language language, bool isStage)
    {
        var hasPhones = hall.Corners.Any(c => c.Client is { } other && app.Clients[other] is { } phone && IsPhone(phone.Parameters));
        var isLate = hall.Corners.Any(c => c.IsPerson);

        if (isStage || hall.Corners.FirstOrDefault(c => !c.IsPerson) is not { } corner || (hasPhones && app.Clients[client] is { } own && !IsPhone(own.Parameters)))
        {
            return;
        }

        var isAnother = corner.LastUserId != userId;
        Sit(corner, client, userId, language);

        // A friend has come, so the bout against the computer makes room for a real one. The bout of somebody who has left ends too
        if ((isLate || isAnother) && hall.Bout != null)
        {
            StartBout(hall);
        }
    }

    private void Sit(Corner corner, int client, string userId, Language language)
    {
        var coach = _coach.ValueFor(userId);
        (corner.Client, corner.UserId, corner.Coach, corner.Fighter, corner.Rival, corner.Language, corner.LastUserId) = (client, userId, coach.Name, coach.Fighter, null, language, userId);
    }

    private void Depart(int client)
    {
        CloseEar(client);

        if (!_halls.TryRemove(client, out var hall))
        {
            return;
        }

        foreach (var corner in hall.Corners.Where(c => c.Client == client))
        {
            // The computer now coaches the fighter whose coach has left
            (corner.Client, corner.UserId, corner.Coach, corner.Rival) = (null, "", "", new RivalCoach(0.4, Random.Shared));
        }

        // Somebody from the crowd gets the corner at the next bout
        Show(hall);
    }

    private static bool IsStage(ClientParameters parameters) => parameters.Stage is { Length: > 0 };

    private static bool IsPhone(ClientParameters parameters) => parameters.Corner is { Length: > 0 };

    private IEnumerable<IClient<ClientParameters>> Clients(Hall hall) => app.Clients.Where(c => _halls.TryGetValue(c.SessionId, out var at) && at == hall);

    private int[] ClientIds(Hall hall) => [.. Clients(hall).Select(c => c.SessionId)];

    private Hall HallOf(int client) => _halls.TryGetValue(client, out var hall) ? hall : throw new UserException("You are not at a ring. Reload the page.");

    /// <summary>Shows everybody at a ring what it is like now.</summary>
    private void Show(Hall hall)
    {
        var view = new HallView(hall.Number, hall.With(b => (Phase?)b.Phase) ?? Phase.Entrance, hall.With(b => (int?)b.Winner) ?? -1,
            [.. hall.Corners.Select(c => new CornerView(c.Fighter, c.Client, c.Coach, hall.TalkOf(c.Who), [.. c.Agreed], c.IsThinking, c.Language))]);

        foreach (var client in ClientIds(hall))
        {
            _view.SetFor(client, view with { Corners = [.. view.Corners.Select(c => c.For(client))] });
        }
    }

    private async Task KeepAwakeAsync(int client)
    {
        try
        {
            await ClientFunctions.KeepScreenAwakeAsync(true, client);
        }
        catch (Exception e)
        {
            // The bout can be coached anyway
            Log.Instance.Debug($"The screen of client {client} may go to sleep: {e.Message}");
        }
    }

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
