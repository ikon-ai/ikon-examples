return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has an instance of their own: an offer is a confidential business document, so nobody else is ever in the instance that reads it.
// Somebody who opens a shared table reads it in their own instance, which gets the table from the database and never an offer.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Board">A shared table to read.</param>
/// <param name="W">Weights that somebody proposes for it, one for each requirement, as "5.3.2.1".</param>
public record ClientParameters(string? Board = null, string? W = null);

[App]
[PersonalData("shortlist_offer", "user_id")]
[PersonalData("shortlist_board", "user_id")]
[PersonalData("shortlist_link", "user_id")]
[PersonalData("shortlist_used", "user_id")]
public partial class ShortlistApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 14;

    // The colours of branding/brand.md, and of frontend-node/src/lib/shortlist/shortlist.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F3F2EE",
        ["foreground"] = "#14161A",
        ["card"] = "#FFFFFF",
        ["popover"] = "#FFFFFF",
        ["muted"] = "#E9E8E2",
        ["muted-foreground"] = "#646973",
        ["border"] = "#E2E1DB",
        ["primary"] = "#14161A",
        ["primary-foreground"] = "#FFFFFF",
        ["radius"] = "rounded-lg",
        ["font-sans"] = "Manrope",
        ["font-body"] = "Manrope",
        ["font-heading"] = "Manrope",
        ["font-mono"] = "DM Mono",
        ["text-primary"] = "#14161A",
        ["text-secondary"] = "#14161A",
        ["text-tertiary"] = "#646973",
        ["text-quaternary"] = "#646973",
    });

    private Audio Audio { get; } = new(app);

    private readonly ClientReactive<string?> _problem = new(null);

    private string UserId => app.SessionIdentity.UserId ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException or DocException)
            {
                _problem.Value = args.Exception.Message;
                return;
            }

            // Only the kind of failure: its text can hold words of an offer or a requirement
            Log.Instance.Error($"A press failed on the page of user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The page opens without the database. Nothing that costs money runs until a count can be saved
            PrepareTablesAsync().ObserveInBackground();
            _samples = LoadSamplesAsync();

            // When this instance misses this signal, nothing from before the deletion is saved anyway, because the statements that save check the mark in the database
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });

            // A reader's page that misses this signal shows the old table until it is opened again. Nothing that is saved changes
            LinkGone.Subscribe(HearGone, onMissed: () => { });
        });

        // What is still waiting to be saved is saved before the instance goes
        app.OnStopping(async () => await FlushAsync());

        ListenToMicrophone();
        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        _isGuest.SetFor(client, context.IsAnonymous);

        if (parameters.Board is { Length: > 0 } id)
        {
            await OpenLinkAsync(client, context.UserId, id, parameters.W);
            return;
        }

        // The page opens on the ready comparison at once, and the join does not wait for the database
        var turn = _turns.Begin(client);
        await OpenSamplesAsync(client);
        OpenMineAsync(client, context.UserId, turn).ObserveInBackground(e => Log.Instance.Error($"The comparison of user {context.UserId} could not be opened on arrival: {e.GetType().Name}"));
    }

    private static string Short(string id) => Stored.Short(id);

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
