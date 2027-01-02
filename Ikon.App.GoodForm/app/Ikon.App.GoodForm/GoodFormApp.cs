return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance serves many pages, and each page has a session of its own in it. Nothing is shared between pages but the database.
public record SessionIdentity();

/// <param name="Set">A set somebody shared, shown as a replay.</param>
public record ClientParameters(string? Set = null);

[App]
[PersonalData("goodform_person", "user_id")]
[PersonalData("goodform_set", "user_id")]
[PersonalData("goodform_used", "user_id")]
public partial class GoodFormApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 12;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#0B1320",
        ["foreground"] = "#EAF2FF",
        ["card"] = "#131E33",
        ["muted"] = "#1B2944",
        ["muted-foreground"] = "#8FA3C4",
        ["border"] = "#263657",
        ["primary"] = "#B8F25A",
        ["primary-foreground"] = "#0B1320",
        ["font-sans"] = "Barlow",
        ["font-body"] = "Barlow",
        ["font-heading"] = "Barlow Condensed",
        ["font-mono"] = "JetBrains Mono",
        ["text-primary"] = "#EAF2FF",
        ["text-secondary"] = "#EAF2FF",
        ["text-tertiary"] = "#8FA3C4",
        ["text-quaternary"] = "#8FA3C4",
        ["radius"] = "rounded-xl",
    });

    private Audio Audio { get; } = new(app);

    private readonly ConcurrentDictionary<int, Session> _sessions = new();

    // Each page gets only its own session: what it shows, the sample it plays and the replays of its review
    [ServerOnly]
    private readonly ClientReactive<GoodFormNodes.Studio?> _studio = new(null);
    [ServerOnly]
    private readonly ClientReactive<string> _track = new("");
    [ServerOnly]
    private readonly ClientReactive<string> _clips = new("");
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isForgetting = new(false);
    private readonly ClientReactive<string?> _deleting = new(null);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            var client = ReactiveScope.ClientId;

            if (args.Exception is not UserException)
            {
                Log.Instance.Error($"A press of client {client} failed: {args.Exception.GetType().Name}");
            }

            if (_sessions.TryGetValue(client, out var session))
            {
                session.Problem = args.Exception is UserException refused ? refused.Message : "That didn't work. Try again.";
                Show(session);
            }
        };

        app.OnStarting(async () =>
        {
            await CreateTablesAsync();
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => RecheckForgottenAsync().ObserveInBackground());
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context.ClientSessionId, context.UserId, context.IsAnonymous, parameters));

        app.OnClientLeft(async context => Depart(context.ClientSessionId));

        app.OnMessage<JointFrame>(async (frame, client) => await HearFrameAsync(client, frame));

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(int client, string userId, bool isGuest, ClientParameters parameters)
    {
        var session = _sessions[client] = new Session(client, userId) { IsGuest = isGuest };

        try
        {
            (session.HasAgreed, session.IsMuted) = await PersonAsync(userId);
        }
        catch (Exception e)
        {
            // The page works without it: the notice is shown again, and the voice is on
            Log.Instance.Warning($"The settings of user {userId} could not be read: {e.GetType().Name}");
        }

        if (parameters.Set is { Length: > 0 } shared)
        {
            await VisitAsync(session, shared);
        }

        // The page may have closed during the waits above, and then nothing of it must stay
        if (app.Clients.All(c => c.SessionId != client))
        {
            Depart(client);
            return;
        }

        if (session.Stage == Stage.Home)
        {
            // Why a shared set could not be opened stays on the first screen
            var problem = session.Problem;
            StartSample(session, Samples.First(session.Movement), isLoop: true, session.No);
            session.Problem = problem;
        }

        Show(session);
    }

    private void Depart(int client)
    {
        if (_sessions.TryRemove(client, out var session))
        {
            lock (session.Gate)
            {
                // Whatever is still being made for this page finds another number and is dropped
                session.No++;
                session.Engine = null;
            }
        }
    }

    private Session SessionOf(int client) => _sessions.TryGetValue(client, out var session) ? session : throw new UserException("This page can't go on. Reload it to start again.");

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
