return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance for each person: their job, and the photo it began with, are in nobody else's instance.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Card">The id of a job card that somebody gave a link, when the page was opened by that link.</param>
public record ClientParameters(string? Card = null);

[App]
[PersonalData("loosescrew_job", "user_id")]
[PersonalData("loosescrew_card", "user_id")]
[PersonalData("loosescrew_used", "user_id")]
public partial class LooseScrewApp(IApp<SessionIdentity, ClientParameters> app)
{
    // The colours of branding/brand.md, and of loosescrew.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#17403A",
        ["foreground"] = "#1E1B16",
        ["card"] = "#EFD9A7",
        ["popover"] = "#F6E7C3",
        ["muted"] = "#E3CB94",
        ["muted-foreground"] = "#5C5140",
        ["border"] = "#B89C5E",
        ["primary"] = "#F2541B",
        ["primary-foreground"] = "#1E1B16",
        ["font-sans"] = "Barlow",
        ["font-body"] = "Barlow",
        ["font-heading"] = "Big Shoulders Display",
        ["text-primary"] = "#1E1B16",
        ["text-secondary"] = "#1E1B16",
        ["text-tertiary"] = "#5C5140",
        ["text-quaternary"] = "#5C5140",
        ["radius"] = "rounded-md",
    });

    private Audio Audio { get; } = new(app);

    private string UserId => app.SessionIdentity.UserId ?? "";

    // Guards the job, its photo and everything else that is decided here
    private readonly Lock _gate = new();

    /// <summary>What a page shows, as the page reads it (frontend-node/src/lib/loosescrew/types.ts). Server-side, so that a page gets it only through the node that draws it.</summary>
    [ServerOnly]
    private readonly ClientReactive<string> _view = new("");
    private readonly ClientReactive<string?> _problem = new(null);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press of user {UserId} failed: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The sample jobs run without the database. A photo is looked at only after it is counted there, and saving and links need it too. The page says so when one of these fails
            PrepareTablesAsync().ObserveInBackground();
            // A deletion that this instance does not hear of still holds: the statement that saves a job checks the mark in the database
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            // A stopped link opens nothing, because its card is deleted. This only takes the card off pages that have it open already, and one that misses it shows the card until it is reloaded
            LinkStopped.Subscribe(HearStopped, onMissed: () => { });
        });

        app.OnClientJoined(async (context, parameters) => Arrive(context, parameters));
        UI.Root([Page.Default], content: Render);
    }

    private void Arrive(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        KeepAwakeAsync(client).ObserveInBackground();

        if (parameters.Card is { Length: > 0 } card)
        {
            OpenCardPageAsync(client, card).ObserveInBackground();
            return;
        }

        // An instance belongs to one person. A page of anybody else gets nothing of it
        if (context.UserId != UserId)
        {
            return;
        }

        Show();
        LoadJobAsync().ObserveInBackground();
        LoadLinksAsync().ObserveInBackground();
    }

    /// <summary>The pages that show the person's own bench and job, and not somebody's card behind a link.</summary>
    private bool IsBench(IClient<ClientParameters> client) => client.UserId == UserId && client.Parameters.Card is not { Length: > 0 };

    private IEnumerable<int> Benches => app.Clients.Where(IsBench).Select(c => c.SessionId);

    /// <summary>Tells every page of the person something that went wrong or was dropped.</summary>
    private void Tell(string words)
    {
        foreach (var client in Benches)
        {
            _problem.SetFor(client, words);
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
            // The job goes on, and the person wakes the screen by touching it
            Log.Instance.Debug($"The screen of client {client} may go to sleep: {e.GetType().Name}");
        }
    }
}
