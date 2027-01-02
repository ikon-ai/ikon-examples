return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has an instance of their own: a contract is private, so nobody else is ever in the instance that reads it.
// Somebody who opens a shared comparison reads it in their own instance, which gets the changed words from the database and never a version.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Compare">A comparison to read: one's own, or one that its owner gave a link.</param>
public record ClientParameters(string? Compare = null);

[App]
[PersonalData("redline_compare", "user_id")]
[PersonalData("redline_used", "user_id")]
public partial class RedlineApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 14;

    // The colours of branding/brand.md, and of frontend-node/src/lib/redline/redline.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F4F5F8",
        ["foreground"] = "#14161C",
        ["card"] = "#FFFFFF",
        ["popover"] = "#FFFFFF",
        ["muted"] = "#E9EBF0",
        ["muted-foreground"] = "#5F6677",
        ["border"] = "#DFE2E9",
        ["primary"] = "#14161C",
        ["primary-foreground"] = "#FFFFFF",
        ["radius"] = "rounded-xl",
        ["font-sans"] = "Instrument Sans",
        ["font-body"] = "Instrument Sans",
        ["font-heading"] = "Instrument Sans",
        ["font-mono"] = "JetBrains Mono",
        ["text-primary"] = "#14161C",
        ["text-secondary"] = "#14161C",
        ["text-tertiary"] = "#5F6677",
        ["text-quaternary"] = "#5F6677",
    });

    private Audio Audio { get; } = new(app);

    private readonly ClientReactive<string?> _problem = new(null);

    private string UserId => app.SessionIdentity.UserId ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException or SourceException)
            {
                _problem.Value = args.Exception.Message;
                return;
            }

            // Only the kind of failure: its text can hold words of a contract or a question
            Log.Instance.Error($"A press failed on the page of user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The page opens without the database. Nothing that costs money runs until a count can be saved
            PrepareTablesAsync().ObserveInBackground();
            _sample = LoadSampleAsync();

            // A deletion that this instance does not hear of still holds: the statements that save check the mark in the database.
            // A stopped link opens nothing; hearing of it only takes it off pages that have it open already
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            LinkStopped.Subscribe(HearStopped, onMissed: () => { });
        });

        ListenToMicrophone();
        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        _isGuest.SetFor(client, context.IsAnonymous);

        if (parameters.Compare is { Length: > 0 } id)
        {
            await OpenAsync(client, context.UserId, id, byLink: true);
            return;
        }

        // The page opens on the ready pair at once, and the join does not wait for the database
        await OpenSampleAsync(client);
        OpenNewestAsync(client, context.UserId).ObserveInBackground(e => Log.Instance.Error($"The comparisons of user {context.UserId} could not be opened on arrival: {e.GetType().Name}"));
    }

    private static string Short(string id) => Stored.Short(id);

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
