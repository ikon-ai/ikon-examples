return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per room that friends share (?room=). Without a room, one instance serves everybody who races alone.
public record SessionIdentity(string? Room);

/// <param name="Track">The track a shared link opens.</param>
/// <param name="Stage">Any value makes this the big screen of its room.</param>
/// <param name="Wheel">Any value makes this phone a wheel for a car on the big screen.</param>
public record ClientParameters(string? Track = null, string? Stage = null, string? Wheel = null);

[App]
[PersonalData("slipstream_driver", "user_id")]
[PersonalData("slipstream_lap", "user_id")]
[PersonalData("slipstream_result", "user_id")]
[PersonalData("slipstream_track", "user_id")]
[PersonalData("slipstream_used", "user_id")]
public partial class SlipstreamApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 9;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#FFF6EA",
        ["foreground"] = "#12312E",
        ["card"] = "#FFFFFF",
        ["muted"] = "#F3E9DA",
        ["muted-foreground"] = "#4E6A66",
        ["border"] = "#DDD3C2",
        ["primary"] = "#FF5A1F",
        ["primary-foreground"] = "#1E0C04",
        ["font-sans"] = "Saira",
        ["font-body"] = "Saira",
        ["font-heading"] = "Saira",
        ["text-primary"] = "#12312E",
        ["text-secondary"] = "#12312E",
        ["text-tertiary"] = "#4E6A66",
        ["text-quaternary"] = "#4E6A66",
    });

    private Audio Audio { get; } = new(app);

    /// <summary>What one window shows of its track.</summary>
    private sealed record PaddockView(Road Road, Heat Heat, BestLap? Best, IReadOnlyList<Standing> Table, bool IsDesigning, string Language);

    private readonly ConcurrentDictionary<int, Paddock> _paddocks = new();
    // It says who drives by their ids, which are not for the others
    [ServerOnly]
    private readonly ClientReactive<PaddockView?> _view = new(null);
    private readonly ClientReactive<string> _caption = new("");

    // From the database, because a room is another instance than the page for racing alone
    private readonly UserReactive<Habits> _habits = new(new Habits("", false, ""));
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly NameFields _nameFields = new();
    private readonly ClientReactive<string?> _nameProblem = new(null);
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isSettings = new(false);
    private readonly ClientReactive<bool> _isForgetting = new(false);
    private readonly ClientReactive<string?> _problem = new(null);

    // The one track of a room, made for the first person who comes
    private readonly SemaphoreSlim _opening = new(1, 1);
    private Paddock? _shared;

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
            Task.Run(RunRacesAsync).ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        app.OnMessage<RaceInput>(async (input, client) =>
        {
            if (_paddocks.TryGetValue(client, out var paddock))
            {
                paddock.Hear(client, input);
            }
        });

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        var habits = await LoadHabitsAsync(context.UserId);
        var language = habits.Language is { Length: > 0 } chosen ? Languages.Of(chosen) : Languages.ForLocale(context.Locale);
        var paddock = await PaddockForAsync(client, parameters.Track, language.Code);
        FillName(client, habits.Name);
        _paddocks[client] = paddock;

        if (DriverOf(parameters) is { } driver)
        {
            paddock.Join(client, context.UserId, habits.Name, driver);
        }

        // The page may have closed during the waits above. Its leaving found nothing to take away then, so the car would be held for nobody
        if (app.Clients.All(c => c.SessionId != client))
        {
            Depart(client);
            return;
        }

        Welcome(paddock, client);

        Show(paddock);

        // Nobody touches the big screen in a race, and a tilted phone isn't touched either
        if (IsStage(parameters) || parameters.Wheel is { Length: > 0 })
        {
            KeepAwakeAsync(client).ObserveInBackground();
        }

        await LoadBestAsync(paddock);
    }

    private async Task<Habits> LoadHabitsAsync(string userId)
    {
        try
        {
            if (await FindHabitsAsync(userId) is { } kept)
            {
                _habits.SetFor(userId, new Habits(kept.IsChecked ? kept.Name : "", kept.IsMuted, kept.Language));

                if (!kept.IsChecked && kept.Name.Length > 0)
                {
                    CheckKeptNameAsync(userId, kept.Name).ObserveInBackground();
                }
            }
        }
        catch (Exception e)
        {
            // The race goes on with a number for a name
            Log.Instance.Warning($"The name and choices of user {userId} could not be read: {e.Message}");
        }

        return _habits.ValueFor(userId);
    }

    private static async Task KeepAwakeAsync(int client)
    {
        try
        {
            await ClientFunctions.KeepScreenAwakeAsync(true, client);
        }
        catch (Exception e)
        {
            // The race can be driven anyway
            Log.Instance.Debug($"The screen of client {client} may go to sleep: {e.Message}");
        }
    }

    private void Depart(int client)
    {
        _nameFields.Close(client);

        if (!_paddocks.TryRemove(client, out var paddock))
        {
            return;
        }

        paddock.Leave(client);

        // Somebody who came to a full grid gets the car
        foreach (var waiting in Clients(paddock).Where(c => paddock.Heat.Of(c.SessionId) == null))
        {
            if (DriverOf(waiting.Parameters) is { } driver)
            {
                paddock.Join(waiting.SessionId, waiting.UserId, _habits.ValueFor(waiting.UserId).Name, driver);
            }
        }

        Show(paddock);
    }

    private static bool IsStage(ClientParameters parameters) => parameters.Stage is { Length: > 0 };

    /// <returns>How a page drives, or null for the big screen, which only shows the race until somebody there asks for a car.</returns>
    private static Driver? DriverOf(ClientParameters parameters) => IsStage(parameters) ? null : parameters.Wheel is { Length: > 0 } ? Driver.Wheel : Driver.Screen;

    private async Task<Paddock> PaddockForAsync(int client, string? track, string language)
    {
        if (!InRoom)
        {
            var alone = new Paddock(await RoadForAsync(client, track));
            await SetLanguageAsync(alone, language);
            return alone;
        }

        await _opening.WaitAsync();

        try
        {
            if (_shared == null)
            {
                var shared = new Paddock(await RoadForAsync(client, track)) { Season = await SeasonAsync(), IsPrivate = true };
                await SetLanguageAsync(shared, language);
                _shared = shared;
            }

            return _shared;
        }
        finally
        {
            _opening.Release();
        }
    }

    private async Task<Road> RoadForAsync(int client, string? id)
    {
        if (id is not { Length: > 0 and <= 40 })
        {
            return ReadyTracks.Road(ReadyTracks.All[0].Id)!;
        }

        try
        {
            if (await FindRoadAsync(id) is { } road)
            {
                return road;
            }

            _problem.SetFor(client, "That track no longer exists. Here is another one.");
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Track {id} could not be read: {e}");
            _problem.SetFor(client, "That track could not be opened. Here is another one.");
        }

        return ReadyTracks.Road(ReadyTracks.All[0].Id)!;
    }

    private IEnumerable<IClient<ClientParameters>> Clients(Paddock paddock) => app.Clients.Where(c => _paddocks.TryGetValue(c.SessionId, out var at) && at == paddock);

    /// <summary>Shows everybody on a track what it is like now.</summary>
    private void Show(Paddock paddock)
    {
        var view = new PaddockView(paddock.Road, paddock.Heat, paddock.Best, paddock.Season.Table, paddock.IsDesigning, paddock.Booth.Language);

        foreach (var (client, _) in _paddocks.Where(p => p.Value == paddock))
        {
            _view.SetFor(client, view);
        }
    }

    private async Task LoadBestAsync(Paddock paddock)
    {
        var track = paddock.Road.Track.Id;

        try
        {
            paddock.SetBest(track, await BestLapAsync(track));
            Show(paddock);
        }
        catch (Exception e)
        {
            // The track can be raced on without its best lap
            Log.Instance.Warning($"The best lap of track {track} could not be read: {e.Message}");
        }
    }

    private Paddock PaddockOf(int client) => _paddocks.TryGetValue(client, out var paddock) ? paddock : throw new UserException("You are not on a track. Reload the page.");

    private async Task GoToAsync(Track track)
    {
        var paddock = PaddockOf(ReactiveScope.ClientId);

        if (paddock.Road.Track.Id != track.Id)
        {
            await SwitchAsync(paddock, ReadyTracks.Road(track.Id)!);
        }
        else if (!InRoom)
        {
            Start(paddock);
        }
    }

    /// <param name="mayWait">A track that took a while to make opens after a race that began meanwhile.</param>
    private async Task SwitchAsync(Paddock paddock, Road road, bool mayWait = false)
    {
        if (!paddock.Switch(road, mayWait))
        {
            if (mayWait)
            {
                return;
            }

            throw new UserException("Wait until the race is over.");
        }

        Show(paddock);
        await LoadBestAsync(paddock);
        await SendGhostAsync(paddock);

        // Alone there is nobody to wait for
        if (!InRoom)
        {
            Start(paddock);
        }
    }

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);

    /// <summary>Opens the QR code for phones. Somebody who races alone moves to a room first, and this page becomes its big screen.</summary>
    private async Task OpenBigScreenAsync()
    {
        if (InRoom)
        {
            _isInviting.Value = true;
            return;
        }

        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId(), track = PaddockOf(ReactiveScope.ClientId).Road.Track.Id, stage = 1 }));
    }

    /// <summary>Gives the big screen a car of its own, driven with its keys, or takes it away.</summary>
    private void DriveHere(bool isDriving)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var paddock = PaddockOf(client);

        if (isDriving)
        {
            paddock.Join(client, userId, _habits.Value.Name, Driver.Screen);

            if (paddock.Heat.Of(client) == null)
            {
                throw new UserException("All cars are taken.");
            }
        }
        else
        {
            paddock.Leave(client);
        }

        Show(paddock);
    }
}
