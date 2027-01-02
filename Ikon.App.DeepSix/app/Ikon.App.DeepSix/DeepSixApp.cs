return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per room that a crew shares (?room=). Without a room, an instance serves up to 24 people who each dive alone.
public record SessionIdentity(string? Room);

/// <param name="Stage">Any value makes this page the big screen of its room: the boat, and no station.</param>
/// <param name="Log">The log of a dive, to read.</param>
/// <param name="Mission">A mission to dive, ready or made from a wish.</param>
/// <param name="Pace">In a local run, how many times faster the dive runs, for looking at its end.</param>
public record ClientParameters(string? Stage = null, string? Log = null, string? Mission = null, string? Pace = null);

[App]
[PersonalData("deepsix_mission", "user_id")]
[PersonalData("deepsix_log_crew", "user_id")]
[PersonalData("deepsix_used", "user_id")]
public partial class DeepSixApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 10;

    // The colours of branding/brand.md, and of deepsix.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#FBF3DF",
        ["foreground"] = "#12303A",
        ["card"] = "#FFFBEF",
        ["muted"] = "#EFE3C4",
        ["muted-foreground"] = "#4C6670",
        ["border"] = "#D9C79A",
        ["primary"] = "#12303A",
        ["primary-foreground"] = "#FBF3DF",
        ["font-sans"] = "Nunito",
        ["font-body"] = "Nunito",
        ["font-heading"] = "Chango",
        ["text-primary"] = "#12303A",
        ["text-secondary"] = "#12303A",
        ["text-tertiary"] = "#4C6670",
        ["text-quaternary"] = "#4C6670",
        ["radius"] = "rounded-2xl",
    });

    private Audio Audio { get; } = new(app);

    /// <summary>What a page knows about its boat besides what moves.</summary>
    /// <param name="Holders">For each station: 0 when a computer hand has it, 1 when this page has it, 2 when another person has it.</param>
    /// <param name="IsLogLost">The log of the dive that has ended could not be saved, so it gets no link.</param>
    /// <param name="People">How many pages of the boat are not big screens.</param>
    /// <param name="IsFull">Whether the next page to come lands on another boat.</param>
    /// <param name="Vote">The vote about beginning again that is open, if any.</param>
    private sealed record BoatView(int Number, string Mission, string Brief, Ending Ending, IReadOnlyList<int> Holders, DiveLog? Log, string? LogId, bool IsLogLost, int People, bool IsFull, VoteView? Vote);

    /// <param name="HasAgreed">Whether this page's person has said yes.</param>
    private sealed record VoteView(string Mission, int Agreed, int Of, bool HasAgreed);

    private readonly ConcurrentDictionary<int, Boat> _boats = new();

    [ServerOnly]
    private readonly ClientReactive<BoatView?> _view = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    private readonly Boat _shared = new();

    private bool InRoom => app.SessionIdentity.Room is { Length: > 0 };

    // A room's name is the key to it, so the log never has it
    private string Place => InRoom ? "a room" : "the page for one";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in {Place}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The boat dives without the database: only missions from wishes, logs and the captain's own words need it, and each of them does without when it is not there
            PrepareTablesAsync().ObserveInBackground();
            // A deletion that this instance does not hear of is still kept: the statement that saves a log or a mission checks the mark in the database.
            // Until its dive is over, the instance only goes on showing the person at their station
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            Task.Run(RunBoatsAsync).ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        app.OnMessage<StationInput>(async (input, client) => Touch(client, input));
        ListenToCrew();
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;

        if (parameters.Log is { Length: > 0 } logId)
        {
            // What cannot be an id is not looked up, and its page says that the log is gone
            if (Stored.MayBeId(logId))
            {
                await OpenLogPageAsync(client, logId);
            }
            else
            {
                _logPage.SetFor(client, (true, null, false));
            }

            return;
        }

        // Only a link to a mission waits for the database: the dive it starts with has to be known. Everything else is read while the boat already shows
        var wanted = Stored.MayBeId(parameters.Mission) ? await FindMissionAsync(client, parameters.Mission!) : null;

        // The page may have been closed while the database was slow
        if (app.Clients[client] == null)
        {
            return;
        }

        LoadMissionsAsync(client, context.UserId).ObserveInBackground();

        var boat = InRoom ? _shared : new Boat();
        boat.Wanted ??= wanted;

        if (app.GlobalState.ServerRunType == ServerRunType.Local && double.TryParse(parameters.Pace, NumberStyles.Float, CultureInfo.InvariantCulture, out var pace))
        {
            boat.Pace = Math.Clamp(pace, 1, 20);
        }
        _boats[client] = boat;
        Show(boat);

        if (IsStage(parameters))
        {
            KeepAwakeAsync(client).ObserveInBackground();
        }
    }

    private void Depart(int client)
    {
        DropPresses(client);

        if (_boats.TryRemove(client, out var boat))
        {
            boat.Leave(client);

            // The next crew to come into an empty room finds a boat at its mooring, and nothing of the last crew's dive
            if (ClientIds(boat).Length == 0)
            {
                boat.Close();
            }

            Show(boat);
        }
    }

    private static bool IsStage(ClientParameters parameters) => parameters.Stage is { Length: > 0 };

    private IEnumerable<IClient<ClientParameters>> Clients(Boat boat) => app.Clients.Where(c => _boats.TryGetValue(c.SessionId, out var at) && at == boat);

    private int[] ClientIds(Boat boat) => [.. Clients(boat).Select(c => c.SessionId)];

    private Boat BoatOf(int client) => _boats.TryGetValue(client, out var boat) ? boat : throw new UserException("You are not on a boat. Reload the page.");

    /// <summary>People who can stand at a station: everybody but the big screens.</summary>
    private int People(Boat boat) => Clients(boat).Count(c => !IsStage(c.Parameters));

    /// <summary>The users who have a say on a boat: everybody at a page of it that is not a big screen.</summary>
    private string[] Aboard(Boat boat) => [.. Clients(boat).Where(c => !IsStage(c.Parameters)).Select(c => c.UserId).Distinct()];

    private int MostStations(Boat boat) => Room.MostStations(People(boat));

    /// <summary>Shows everybody on a boat what it is like now.</summary>
    private void Show(Boat boat)
    {
        var mission = boat.With(d => d.Mission);
        var people = People(boat);
        var isFull = Room.IsFull(people, Clients(boat).Count() - people);
        var aboard = Aboard(boat);
        var asked = boat.Decide(restart => restart.Asked);

        foreach (var client in Clients(boat))
        {
            var vote = asked == null ? null : new VoteView(asked.Mission.Name, aboard.Count(asked.Agreed.Contains), aboard.Length, asked.Agreed.Contains(client.UserId));
            _view.SetFor(client.SessionId, new BoatView(boat.Number, mission?.Name ?? "", mission?.Brief ?? "", boat.With(d => (Ending?)d.Ending) ?? Ending.None,
                [.. boat.Holders.Select(h => h == null ? 0 : h == client.SessionId ? 1 : 2)], boat.Log, boat.LogId, boat.IsLogLost, people, isFull, vote));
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
            // The dive can be watched anyway
            Log.Instance.Debug($"The screen of client {client} may go to sleep: {e.GetType().Name}");
        }
    }

    private static string Short(string id) => Stored.Short(id);

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
