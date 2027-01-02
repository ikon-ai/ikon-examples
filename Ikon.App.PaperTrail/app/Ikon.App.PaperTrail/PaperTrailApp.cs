return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance for each person: their reports and receipt pictures are in nobody else's instance.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Review">The id of a report that its owner sent for approval, when the page was opened by that link.</param>
public record ClientParameters(string? Review = null);

[App]
[PersonalData("papertrail_report", "user_id")]
[PersonalData("papertrail_receipt", "user_id")]
[PersonalData("papertrail_share", "user_id")]
[PersonalData("papertrail_used", "user_id")]
public partial class PaperTrailApp(IApp<SessionIdentity, ClientParameters> app)
{
    // The colours of branding/brand.md, and of papertrail.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#ECE7DF",
        ["foreground"] = "#1A1916",
        ["card"] = "#FAF8F4",
        ["popover"] = "#FAF8F4",
        ["muted"] = "#E1DBD0",
        ["muted-foreground"] = "#6B665C",
        ["border"] = "#D3CCBF",
        ["primary"] = "#1A1916",
        ["primary-foreground"] = "#FAF8F4",
        ["font-sans"] = "Hanken Grotesk",
        ["font-body"] = "Hanken Grotesk",
        ["font-heading"] = "Hanken Grotesk",
        ["font-mono"] = "JetBrains Mono",
        ["text-primary"] = "#1A1916",
        ["text-secondary"] = "#1A1916",
        ["text-tertiary"] = "#6B665C",
        ["text-quaternary"] = "#6B665C",
        ["radius"] = "rounded-lg",
    });

    private string UserId => app.SessionIdentity.UserId ?? "";

    // Guards the reports, their receipts and everything else that is decided here
    private readonly Lock _gate = new();

    /// <summary>What a page shows, as the page reads it (frontend-node/src/lib/papertrail/types.ts). Server-side, so that a page gets it only through the node that draws it.</summary>
    [ServerOnly]
    private readonly ClientReactive<string> _view = new("");

    /// <summary>The picture of the receipt that this page has open, as a data URL. Only the owner's own pages ever get one.</summary>
    [ServerOnly]
    private readonly ClientReactive<string> _picture = new("");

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
            // The sample trip runs without the database: only a person's own reports, the day's limits and links need it, and each says so when it is not there
            PrepareTablesAsync().ObserveInBackground();
            // A deletion that this instance does not hear of still holds: the transaction that saves a report, a receipt, a link or a decision checks the mark in the database
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            // A missed word about a link changes nothing that is saved: the owner's page reads the decision again at its next visit, and a stopped link's row is gone
            LinkChanged.Subscribe(HearLink, onMissed: () => { });
        });

        app.OnClientJoined(async (context, parameters) => Arrive(context, parameters));
        app.OnClientLeft(async context => Leave(context.ClientSessionId));
        UI.Root([Page.Default], content: Render);
    }

    private void Arrive(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        _isGuest.SetFor(client, context.IsAnonymous);

        if (parameters.Review is { Length: > 0 } review)
        {
            OpenReviewAsync(client, review).ObserveInBackground();
            return;
        }

        // An instance belongs to one person. A page of anybody else gets nothing of it
        if (context.UserId != UserId)
        {
            return;
        }

        lock (_gate)
        {
            // A new page opens on the report the person last worked on, or on the sample trip
            _at[client] = new Place(_lastReport ?? SampleId, null, "receipts");
        }

        Show();
        LoadAsync().ObserveInBackground();
    }

    private void Leave(int client)
    {
        lock (_gate)
        {
            _at.Remove(client);
        }

        _views.Leave(client);
    }

    /// <summary>The pages that show the person's own desk, and not somebody's report behind a link.</summary>
    private bool IsDesk(IClient<ClientParameters> client) => client.UserId == UserId && client.Parameters.Review is not { Length: > 0 };

    private IEnumerable<int> Desks => app.Clients.Where(IsDesk).Select(c => c.SessionId);

    /// <summary>Tells every page of the person something that went wrong or was dropped.</summary>
    private void Tell(string words)
    {
        foreach (var client in Desks)
        {
            _problem.SetFor(client, words);
        }
    }
}
