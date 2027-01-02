return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per studio (?room=). Everybody with a studio's link hears the same programme at the same moment.
// A page without a room is sent to its person's own studio, which is made the first time.
public record SessionIdentity(string? Room);
public record ClientParameters();

[App]
[PersonalData("onair_studio", "user_id")]
[PersonalData("onair_used", "user_id")]
public partial class OnAirApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 14;

    // The colours of branding/brand.md, and of palette.ts and onair.css in frontend-node/src/lib/onair
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#0E1114",
        ["foreground"] = "#ECEEF0",
        ["card"] = "#161A1F",
        ["card-foreground"] = "#ECEEF0",
        ["popover"] = "#161A1F",
        ["popover-foreground"] = "#ECEEF0",
        ["muted"] = "#1D2228",
        ["muted-foreground"] = "#98A2AD",
        ["border"] = "#2A3139",
        ["input"] = "#2A3139",
        ["primary"] = "#FF4433",
        ["primary-foreground"] = "#0E1114",
        ["font-sans"] = "Inter",
        ["font-body"] = "Inter",
        ["font-heading"] = "Space Grotesk",
        ["font-mono"] = "JetBrains Mono",
        ["text-primary"] = "#ECEEF0",
        ["text-secondary"] = "#ECEEF0",
        ["text-tertiary"] = "#98A2AD",
        ["text-quaternary"] = "#98A2AD",
        ["radius"] = "rounded-lg",
    });

    private Audio Audio { get; } = new(app);

    // Every change to the studio goes through this
    private readonly Lock _gate = new();

    // What every page in the studio shows. It holds no user id: questions carry "host" or a listener's number
    private readonly Reactive<ShowView> _show = new(ShowView.Opening);

    // Who is here and who may break in. Each page is drawn only what its own person may see of it
    private readonly Audience _audience = new();

    [ServerOnly]
    private readonly Reactive<int> _audienceChanged = new(0);

    // What went wrong for this page, shown until it is dismissed
    private readonly ClientReactive<string?> _problem = new(null);

    // The pages that have arrived in the studio. Read and written with the gate held
    private readonly HashSet<int> _arrived = [];

    // Whose studio this is: the host of the session. Empty until the studio has been read
    private string _owner = "";

    // On a page without a room: the id of its person's own studio, which the page then opens, and whether that id could not be read
    private readonly ClientReactive<string> _ownStudio = new("");
    private readonly ClientReactive<bool> _isDoorShut = new(false);

    private Task? _opening;

    private string Room => app.SessionIdentity.Room ?? "";

    // Anybody who knows the room's id hears the programme, so the log gets this hash instead
    private string Tag => _tag ??= Room.Length == 0 ? "lobby" : Stored.Short(Room);
    private string? _tag;

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in studio {Tag} for user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The page opens without the database. Nothing that costs money runs until a count can be saved
            TablesAsync().ObserveInBackground();
        });

        app.OnClientJoined(async context => await ArriveAsync(context));
        app.OnClientLeft(async context => Depart(context.ClientSessionId, context.UserId));

        if (Room.Length > 0)
        {
            // A studio that was cut off for a moment may not have heard of a deletion, so it reads the studio again then
            SomebodyForgotten.Subscribe(somebody => Forget(somebody.UserId), onMissed: () => CheckStillHereAsync().ObserveInBackground());
            ListenToMicrophones();
        }

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context)
    {
        var client = context.ClientSessionId;

        if (Room.Length == 0)
        {
            await SendToOwnStudioAsync(client, context.UserId);
            return;
        }

        Task opening;

        lock (_gate)
        {
            opening = _opening ??= OpenStudioAsync();
        }

        await opening;

        // The page may have been closed while the studio was read
        if (app.Clients[client] == null)
        {
            return;
        }

        lock (_gate)
        {
            // Only a page that arrived can leave: one that closes while it joins must not take another page of its person out of the studio
            if (!_arrived.Add(client))
            {
                return;
            }

            _audience.Arrive(context.UserId, context.UserId == _owner);
            _audienceChanged.Value++;

            // The first screen is already alive: a studio that has no programme of its own plays the sample
            if (_show.Value.Stage == Stage.Idle)
            {
                PutSample();
            }
        }
    }

    /// <summary>
    /// Tells a page without a room which studio is its person's own. The page opens it itself (the "onair-door" node), from its own address and in place of
    /// the address it is at, so "Back" does not lead here and forward again, and it shows a link to press when the browser does not go.
    /// </summary>
    private async Task SendToOwnStudioAsync(int client, string userId)
    {
        try
        {
            var id = await StudioOfAsync(userId).WaitAsync(LongestRead);
            _isDoorShut.SetFor(client, false);
            _ownStudio.SetFor(client, id);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"No studio could be opened for user {userId}: {e.GetType().Name}");
            _isDoorShut.SetFor(client, true);
        }
    }

    private async Task TryTheDoorAgainAsync()
    {
        _isDoorShut.Value = false;
        await SendToOwnStudioAsync(ReactiveScope.ClientId, ReactiveScope.UserId);
    }

    /// <summary>Reads whose studio this is and what it has. A room id that no studio has shows nothing.</summary>
    private async Task OpenStudioAsync()
    {
        if (!Stored.MayBeId(Room))
        {
            Show(v => v with { Stage = Stage.Gone });
            return;
        }

        try
        {
            var studio = await ReadStudioAsync(Room).WaitAsync(LongestRead);

            lock (_gate)
            {
                if (studio == null)
                {
                    Show(v => v with { Stage = Stage.Gone });
                    return;
                }

                _owner = studio.UserId;
                _kept = studio.Kept;

                if (studio.Kept is { } kept)
                {
                    PutKept(kept);
                }
                else
                {
                    Show(v => v with { Stage = Stage.Idle });
                }
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Studio {Tag} could not be read: {e.GetType().Name}");

            lock (_gate)
            {
                // The next page that opens tries again
                _opening = null;
                Show(v => v with { Stage = Stage.Unreachable });
            }
        }
    }

    private void Depart(int client, string userId)
    {
        DropPresses(client);

        lock (_gate)
        {
            if (_arrived.Remove(client))
            {
                _audience.Leave(userId);
                _audienceChanged.Value++;
            }
        }
    }

    private void Show(Func<ShowView, ShowView> change)
    {
        lock (_gate)
        {
            _show.Value = change(_show.Value);
        }
    }

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
