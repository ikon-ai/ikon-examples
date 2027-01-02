return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance for each team (?team=), shared by its manager's screen and its people's phones. The page without a team is the example ward: everybody who looks in shares that
// instance, and each page there has an example of its own, in memory only, so nobody meets what the visitor before them did.
public record SessionIdentity(string? Team);

public record ClientParameters();

// Deleting an account deletes the teams it owns with everything in them, and what the person asked for or claimed in other people's teams. "Delete my data" does the same for a guest (RotaApp.People.cs)
[App]
[PersonalData("rota_team", "user_id")]
[PersonalData("rota_member", "user_id")]
[PersonalData("rota_ask", "user_id")]
[PersonalData("rota_ask", "other_user_id")]
[PersonalData("rota_used", "user_id")]
public partial class RotaApp(IApp<SessionIdentity, ClientParameters> app)
{
    // The colours of branding/brand.md, and of rota.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F3F4F1",
        ["foreground"] = "#15201C",
        ["card"] = "#FFFFFF",
        ["popover"] = "#FFFFFF",
        ["muted"] = "#E6E9E4",
        ["muted-foreground"] = "#5C6964",
        ["border"] = "#D5DAD4",
        ["primary"] = "#0E6B5C",
        ["primary-foreground"] = "#FFFFFF",
        ["font-sans"] = "IBM Plex Sans",
        ["font-body"] = "IBM Plex Sans",
        ["font-heading"] = "IBM Plex Sans",
        ["font-mono"] = "IBM Plex Mono",
        ["text-primary"] = "#15201C",
        ["text-secondary"] = "#15201C",
        ["text-tertiary"] = "#5C6964",
        ["text-quaternary"] = "#5C6964",
        ["radius"] = "rounded-md",
    });

    private string TeamId => app.SessionIdentity.Team ?? "";

    /// <summary>The instance without a team, where every page has the example ward.</summary>
    private bool IsFront => TeamId.Length == 0;

    // Guards the boards, the pages and everything else that is decided here
    private readonly Lock _gate = new();

    /// <summary>What a page shows, as the page reads it (frontend-node/src/lib/rota/types.ts). Server-side, and built for each page on its own: a wish's own words are in it only for who may read them.</summary>
    [ServerOnly]
    private readonly ClientReactive<string> _view = new("");

    /// <summary>What dropping the shift that this page has picked up would do, cell by cell.</summary>
    [ServerOnly]
    private readonly ClientReactive<string> _targets = new("");

    private readonly ClientReactive<string?> _problem = new(null);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException or Refused)
            {
                _problem.Value = args.Exception.Message;
                return;
            }

            Log.Instance.Error($"A press of user {ReactiveScope.UserId} failed: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The example runs without the database: only teams, the day's limits and deletions need it, and each says so when it is not there
            PrepareAsync().ObserveInBackground();
            // A deletion that this instance does not hear of still holds: the statement that saves anything checks the mark in the database
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            // A team that is deleted from another instance's list. Without the signal this instance finds out at its next save, which then updates no row
            TeamDeleted.Subscribe(HearDeleted, onMissed: () => { });

            if (IsFront)
            {
                // The example's plan is solved before the first visitor comes, and not while the app's lock is held
                lock (_gate)
                {
                    WardFor(ExampleStart());
                }
            }
        });

        app.OnClientJoined(async (context, _) => Arrive(context));
        app.OnClientLeft(async context => Leave(context.SessionId));
        UI.Root([Page.Default], content: Render);
    }

    private readonly Dictionary<int, Seat> _seats = [];

    private void Arrive(Context context)
    {
        var client = context.ClientSessionId;
        var userId = context.UserId ?? "";

        lock (_gate)
        {
            _seats[client] = new Seat { UserId = userId, IsGuest = context.IsAnonymous, Zone = context.Timezone ?? "" };

            if (!IsFront)
            {
                Seen();
            }
        }

        Show(client);
        Start(client, () => ListTeamsAsync(client, userId));

        if (IsFront)
        {
            Start(client, () => PutExampleAsync(client, userId));
        }
        else
        {
            LoadAsync().ObserveInBackground();
        }
    }

    private void Leave(int client)
    {
        lock (_gate)
        {
            _seats.Remove(client);
            _examples.Remove(client);
        }

        _views.Leave(client);
    }

    /// <summary>Runs what a press started beside the page's other presses, so that a wish the AI is reading, or names that are being checked, never keep a drag or a "why me?" waiting. A refusal is shown on the page that pressed.</summary>
    private void Start(int client, Func<Task> work) => RunAsync(client, work).ObserveInBackground();

    private async Task RunAsync(int client, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception e) when (e is UserException or Refused)
        {
            Tell(client, e.Message);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A press of client {client} failed: {e.GetType().Name}");
            Tell(client, "That didn't work. Try again.");
        }
    }

    private void Tell(int client, string text)
    {
        if (app.Clients[client] != null)
        {
            _problem.SetFor(client, text);
        }
    }

    /// <summary>The first letters of this team's id, for the log. The whole id opens the team's plan, so the log never has it.</summary>
    private string TeamMark => Stored.Short(TeamId);
}
