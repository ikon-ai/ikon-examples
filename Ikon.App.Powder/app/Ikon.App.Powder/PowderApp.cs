return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per slope that friends share (?room=). Without a room, one instance serves everybody who rides alone.
public record SessionIdentity(string? Room);

/// <param name="Run">The mountain a shared link opens.</param>
/// <param name="Invite">Any value opens the page with the link for friends.</param>
public record ClientParameters(string? Run = null, string? Invite = null);

[App]
[PersonalData("powder_rider", "user_id")]
[PersonalData("powder_ride", "user_id")]
[PersonalData("powder_mountain", "user_id")]
[PersonalData("powder_used", "user_id")]
public partial class PowderApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 9;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#EEF1FA",
        ["foreground"] = "#1B2140",
        ["card"] = "#FFFFFF",
        ["muted"] = "#DDE3F3",
        ["muted-foreground"] = "#566087",
        ["border"] = "#C9D1E8",
        ["primary"] = "#D81B56",
        ["primary-foreground"] = "#FFFFFF",
        ["font-sans"] = "Kanit",
        ["font-body"] = "Kanit",
        ["font-heading"] = "Kanit",
        ["text-primary"] = "#1B2140",
        ["text-secondary"] = "#1B2140",
        ["text-tertiary"] = "#566087",
        ["text-quaternary"] = "#566087",
    });

    /// <summary>What one window shows of its hill.</summary>
    /// <param name="Waiting">A mountain from a wish that was finished during a ride.</param>
    private sealed record HillView(Mountain Mountain, Race Race, IReadOnlyList<Best> Bests, bool IsDesigning, Mountain? Waiting);

    private readonly ConcurrentDictionary<int, Hill> _hills = new();
    // It says who rides by their ids, which are not for the others
    [ServerOnly]
    private readonly ClientReactive<HillView?> _view = new(null);
    private readonly UserReactive<string> _name = new("");
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<string?> _nameProblem = new(null);
    private readonly ClientReactive<bool> _isNaming = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isForgetting = new(false);
    private readonly ClientReactive<string?> _problem = new(null);

    // The one hill of a room, made for the first person who comes
    private readonly SemaphoreSlim _opening = new(1, 1);
    private Hill? _shared;

    private bool InRoom => !RaceRules.IsForEverybody(app.SessionIdentity.Room);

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
            Task.Run(WatchRidesAsync).ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context.ClientSessionId, context.UserId, parameters));

        app.OnClientLeft(async context => Depart(context.ClientSessionId));

        app.OnMessage<SlopeInput>(async (input, client) => Ride(client, input));

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(int client, string userId, ClientParameters parameters)
    {
        var naming = LoadNameAsync(userId);
        var hill = await HillForAsync(client, parameters.Run);
        await naming;
        _nameDraft.SetFor(client, _name.ValueFor(userId));
        _isInviting.SetFor(client, InRoom && parameters.Invite is { Length: > 0 });
        hill.Change(race => RaceRules.Join(race, client, userId, _name.ValueFor(userId)));
        _hills[client] = hill;

        // The page may have closed during the waits above. Its leaving found nobody to take off the slope then, so the rider would stay for good
        if (app.Clients.All(c => c.SessionId != client))
        {
            Depart(client);
            return;
        }

        Show(hill);
        await LoadBestsAsync(hill);
    }

    private void Depart(int client)
    {
        if (_hills.TryRemove(client, out var hill))
        {
            hill.Leave(client);
            Show(hill);
        }
    }

    private async Task<Hill> HillForAsync(int client, string? run)
    {
        if (!InRoom)
        {
            return new Hill(await MountainForAsync(client, run));
        }

        await _opening.WaitAsync();

        try
        {
            return _shared ??= new Hill(await MountainForAsync(client, run));
        }
        finally
        {
            _opening.Release();
        }
    }

    private async Task<Mountain> MountainForAsync(int client, string? run)
    {
        if (run is not { Length: > 0 and <= 40 })
        {
            return ReadyMountains.All[0];
        }

        try
        {
            if (await FindMountainAsync(run) is { } mountain)
            {
                return mountain;
            }

            _problem.SetFor(client, "That mountain no longer exists. Here is another one.");
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Mountain {run} could not be read: {e}");
            _problem.SetFor(client, "That mountain could not be opened. Here is another one.");
        }

        return ReadyMountains.All[0];
    }

    /// <summary>Shows everybody on a hill what it is like now.</summary>
    private void Show(Hill hill)
    {
        var view = new HillView(hill.Mountain, hill.Race, hill.Bests, hill.IsDesigning, hill.Waiting);

        foreach (var client in hill.Clients)
        {
            _view.SetFor(client, view);
        }
    }

    private async Task LoadBestsAsync(Hill hill)
    {
        var mountain = hill.Mountain.Id;

        try
        {
            hill.SetBests(mountain, await BestsAsync(mountain));
            Show(hill);
        }
        catch (Exception e)
        {
            // The mountain can be ridden without its best times
            Log.Instance.Warning($"The best times of mountain {mountain} could not be read: {e.Message}");
        }
    }

    private Hill HillOf(int client) => _hills.TryGetValue(client, out var hill) ? hill : throw new UserException("You are not on a mountain. Reload the page.");

    private async Task GoToAsync(Mountain mountain)
    {
        var hill = HillOf(ReactiveScope.ClientId);

        if (hill.Mountain.Id != mountain.Id)
        {
            await SwitchAsync(hill, mountain, snow: null);
        }
    }

    /// <param name="mayWait">A mountain that took a while to make is offered after a ride that began meanwhile.</param>
    private async Task SwitchAsync(Hill hill, Mountain mountain, Snow? snow, bool mayWait = false)
    {
        if (!hill.Switch(mountain, snow, mayWait))
        {
            if (mayWait)
            {
                return;
            }

            throw new UserException(hill.WhyNotSwitch() ?? "The mountain could not be changed. Try again.");
        }

        Show(hill);
        await LoadBestsAsync(hill);

        foreach (var client in hill.Clients)
        {
            await SendGhostsAsync(hill, client);
        }
    }

    private string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);

    /// <summary>Opens the link for friends. Somebody who rides alone moves to a slope with a link first.</summary>
    private async Task InviteAsync()
    {
        if (InRoom)
        {
            _isInviting.Value = true;
            return;
        }

        await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId(), run = HillOf(ReactiveScope.ClientId).Mountain.Id, invite = 1 }));
    }
}
