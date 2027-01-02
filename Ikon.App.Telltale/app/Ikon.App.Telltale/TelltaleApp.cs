return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per plant (?room=). Everybody with a plant's link sees the same readings at the same moment.
// A page without a room is sent to its person's own plant, which is made the first time.
public record SessionIdentity(string? Room);
public record ClientParameters();

[App]
[PersonalData("telltale_plant", "user_id")]
[PersonalData("telltale_person", "user_id")]
[PersonalData("telltale_used", "user_id")]
public partial class TelltaleApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 14;

    // The colours of branding/brand.md, and of palette.ts and telltale.css in frontend-node/src/lib/telltale
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#0A0E13",
        ["foreground"] = "#E6EDF3",
        ["card"] = "#10161D",
        ["card-foreground"] = "#E6EDF3",
        ["popover"] = "#10161D",
        ["popover-foreground"] = "#E6EDF3",
        ["muted"] = "#18212B",
        ["muted-foreground"] = "#8593A3",
        ["border"] = "#232E3A",
        ["input"] = "#232E3A",
        ["primary"] = "#F5B544",
        ["primary-foreground"] = "#0A0E13",
        ["font-sans"] = "Barlow",
        ["font-body"] = "Barlow",
        ["font-heading"] = "Barlow Condensed",
        ["font-mono"] = "JetBrains Mono",
        ["text-primary"] = "#E6EDF3",
        ["text-secondary"] = "#E6EDF3",
        ["text-tertiary"] = "#8593A3",
        ["text-quaternary"] = "#8593A3",
        ["radius"] = "rounded-md",
    });

    private Audio Audio { get; } = new(app);

    // Every change to the plant goes through this
    private readonly Lock _gate = new();

    // What every page of the plant shows. It holds no user id: people are in it by the name that passed its check, or by their number
    private readonly Reactive<WallView> _wall = new(WallView.Opening);

    // What went wrong for this page, shown until it is dismissed
    private readonly ClientReactive<string?> _problem = new(null);

    // The pages that have arrived at the plant. Read and written with the gate held
    private readonly HashSet<int> _arrived = [];

    // Whose plant this is. Empty until the plant has been read
    private string _owner = "";

    // On a page without a room: the id of its person's own plant, which the page then opens, and whether that id could not be read
    private readonly ClientReactive<string> _ownPlant = new("");
    private readonly ClientReactive<bool> _isDoorShut = new(false);

    private Task? _opening;

    private string Room => app.SessionIdentity.Room ?? "";

    // Anybody who knows the room's id sees the plant, so the log gets this hash instead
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

            Log.Instance.Error($"A press failed in plant {Tag} for user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The page opens without the database. Nothing that costs money runs until a count can be saved
            TablesAsync().ObserveInBackground();
        });

        // Not awaited: the page is drawn at once, as "Starting the plant", and the plant and the person's name are read beside it
        app.OnClientJoined(async context => ArriveAsync(context).ObserveInBackground(e => Log.Instance.Error($"A page of user {context.UserId} could not arrive at plant {Tag}: {e.GetType().Name}")));
        app.OnClientLeft(async context => Depart(context.ClientSessionId, context.UserId));

        app.OnStopping(async () =>
        {
            StopRunning();
            await SaveProgressAsync();
        });

        if (Room.Length > 0)
        {
            // A plant that was cut off for a moment may not have heard of a deletion, so it reads the plant again then
            SomebodyForgotten.Subscribe(somebody => Forget(somebody.UserId), onMissed: () => CheckStillHereAsync().ObserveInBackground());
            SomebodyRenamed.Subscribe(somebody => Renamed(somebody.UserId, somebody.Name.Length == 0 ? null : somebody.Name), onMissed: () => ReadNamesAgainAsync().ObserveInBackground());
            ListenToMicrophones();
        }

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context)
    {
        var client = context.ClientSessionId;

        if (Room.Length == 0)
        {
            await SendToOwnPlantAsync(client, context.UserId);
            return;
        }

        Task opening;

        lock (_gate)
        {
            opening = _opening ??= OpenPlantAsync();
        }

        await opening;

        // Their name, as it passed its check when it was saved. Without it they are an operator with a number
        var (_, name) = await NameOfAsync(context.UserId);

        // The page may have been closed while the plant was read
        if (app.Clients[client] == null)
        {
            return;
        }

        lock (_gate)
        {
            // Only a page that arrived can leave: one that closes while it joins must not take another page of its person off the wall.
            // And one that closed in this very moment has left already, and is not added after that
            if (app.Clients[client] == null || !_arrived.Add(client))
            {
                return;
            }

            _crew.Arrive(context.UserId, name);

            if (_wall.Value.Phase == Phase.Running)
            {
                // The plant stands still while nobody looks, and goes on from where it stood
                StartRunning();
                Show();
            }
        }

        // Its wall was drawn, and asked for readings, before the page had arrived
        if (_waiting.TryRemove(client, out _))
        {
            await SendPastAsync([client]);
        }
    }

    /// <summary>
    /// Tells a page without a room which plant is its person's own. The page opens it itself (the "telltale-door" node), from its own address and in place of
    /// the address it is at, so "Back" does not lead here and forward again, and it shows a link to press when the browser does not go.
    /// </summary>
    private async Task SendToOwnPlantAsync(int client, string userId)
    {
        try
        {
            var id = await PlantOfAsync(userId).WaitAsync(LongestRead);
            _isDoorShut.SetFor(client, false);
            _ownPlant.SetFor(client, id);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"No plant could be opened for user {userId}: {e.GetType().Name}");
            _isDoorShut.SetFor(client, true);
        }
    }

    private async Task TryTheDoorAgainAsync()
    {
        _isDoorShut.Value = false;
        await SendToOwnPlantAsync(ReactiveScope.ClientId, ReactiveScope.UserId);
    }

    private void Depart(int client, string userId)
    {
        DropPresses(client);
        _formats.Where(f => f.Key.Client == client).ToList().ForEach(f => _formats.TryRemove(f.Key, out _));
        _pages.TryRemove(client, out _);
        _waiting.TryRemove(client, out _);
        _answering.TryRemove(client, out _);
        bool isEmpty;

        lock (_gate)
        {
            if (!_arrived.Remove(client))
            {
                return;
            }

            _crew.Leave(userId);
            isEmpty = _arrived.Count == 0;

            if (isEmpty)
            {
                StopRunning();
            }
            else
            {
                Show();
            }
        }

        if (isEmpty)
        {
            // Where the plant stood is kept, so the next visit goes on from there
            SaveProgressAsync().ObserveInBackground();
        }
    }

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
