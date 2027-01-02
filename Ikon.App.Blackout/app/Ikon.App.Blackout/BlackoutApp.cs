return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per room that friends share (?room=). Without a room, an instance serves up to 24 people who each play alone.
public record SessionIdentity(string? Room);

public record ClientParameters();

[App]
[PersonalData("blackout_escape", "user_id")]
[PersonalData("blackout_used", "user_id")]
public partial class BlackoutApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";

    // The colours of branding/brand.md, and of blackout.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#06070A",
        ["foreground"] = "#E9E4D6",
        ["card"] = "#0E1420",
        ["popover"] = "#0E1420",
        ["muted"] = "#161D2B",
        ["muted-foreground"] = "#8E97A8",
        ["border"] = "#273042",
        ["primary"] = "#FFC46B",
        ["primary-foreground"] = "#06070A",
        ["font-sans"] = "Barlow Semi Condensed",
        ["font-body"] = "Barlow Semi Condensed",
        ["font-heading"] = "Saira Stencil One",
        ["text-primary"] = "#E9E4D6",
        ["text-secondary"] = "#E9E4D6",
        ["text-tertiary"] = "#8E97A8",
        ["text-quaternary"] = "#8E97A8",
        ["radius"] = "rounded-md",
    });

    private Audio Audio { get; } = new(app);

    // Every table of this instance: the one of the room, or one for each person who plays alone
    private readonly ConcurrentDictionary<string, Table> _tables = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<int, Table> _seats = new();

    /// <summary>What a page shows, as the page reads it (frontend-node/src/lib/blackout/types.ts). Each page gets only its own clues.</summary>
    [ServerOnly]
    private readonly ClientReactive<string> _view = new("");
    private readonly ClientReactive<string?> _problem = new(null);

    private bool InRoom => Stored.MayBeRoom(app.SessionIdentity.Room);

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
            // The game runs without the database: only the day's limits and the list of escapes need it, and each does without when it is not there
            PrepareTablesAsync().ObserveInBackground();
            // A deletion that this instance does not hear of is still kept: the statement that saves an escape checks the mark in the database
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            Task.Run(RunClockAsync).ObserveInBackground();
        });

        app.OnClientJoined(async (context, _) => Arrive(context));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        ListenToRoom();
        UI.Root([Page.Default], content: Render);
    }

    private void Arrive(Context context)
    {
        var client = context.ClientSessionId;
        var table = _tables.GetOrAdd(InRoom ? "" : context.UserId, _ => new Table());
        bool isNew;

        lock (table.Gate)
        {
            table.EmptySince = null;
            isNew = table.Crew.Arrive(context.UserId, table.Game is { Phase: Phase.Play });
            _seats[client] = table;
        }

        Show(table);
        LoadEscapesAsync(client, context.UserId).ObserveInBackground();
        KeepAwakeAsync(client).ObserveInBackground();

        // Somebody who comes into a game that is going on gets clues, so the others' hands change
        if (isNew && People(table).Length > 1)
        {
            Say(table, Intercom.Say(Cue.Joined, Random.Shared));
        }
    }

    private void Depart(int client)
    {
        DropPresses(client);
        _photos.TryRemove(client, out _);
        _blind.TryRemove(client, out _);

        if (_seats.TryRemove(client, out var table))
        {
            lock (table.Gate)
            {
                if (Clients(table).Length == 0)
                {
                    table.EmptySince = DateTimeOffset.UtcNow;
                }
            }

            Show(table);
        }
    }

    private IClient<ClientParameters>[] Clients(Table table) => [.. app.Clients.Where(c => _seats.TryGetValue(c.SessionId, out var at) && at == table)];

    /// <summary>The users at a table, always in the same order, so that the clues stay where they are when nobody comes or goes.</summary>
    private string[] People(Table table) => [.. Clients(table).Select(c => c.UserId).Distinct().Order(StringComparer.Ordinal)];

    private Table TableOf(int client) => _seats.TryGetValue(client, out var table) ? table : throw new UserException("This page has lost its room. Reload it.");

    private async Task KeepAwakeAsync(int client)
    {
        try
        {
            await ClientFunctions.KeepScreenAwakeAsync(true, client);
        }
        catch (Exception e)
        {
            // The game can be played anyway
            Log.Instance.Debug($"The screen of client {client} may go to sleep: {e.GetType().Name}");
        }
    }

    private static string NewRoom() => RandomNumberGenerator.GetString(Letters, 10);
}
