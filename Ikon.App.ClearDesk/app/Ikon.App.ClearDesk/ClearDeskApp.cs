return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has an instance of their own: mail is private, so nobody else is ever in the instance that holds it. There is no link to share and no page that shows one person's mail to another.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

public record ClientParameters();

[App]
[PersonalData("cleardesk_box", "user_id")]
[PersonalData("cleardesk_thread", "user_id")]
[PersonalData("cleardesk_tone", "user_id")]
[PersonalData("cleardesk_used", "user_id")]
public partial class ClearDeskApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";

    // The colours of branding/brand.md, and of frontend-node/src/lib/cleardesk/cleardesk.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#EDF0F5",
        ["foreground"] = "#161A26",
        ["card"] = "#FFFFFF",
        ["popover"] = "#FFFFFF",
        ["muted"] = "#E1E6EE",
        ["muted-foreground"] = "#5C6478",
        ["border"] = "#DCE1EA",
        ["primary"] = "#161A26",
        ["primary-foreground"] = "#FFFFFF",
        ["radius"] = "rounded-xl",
        ["font-sans"] = "Figtree",
        ["font-body"] = "Figtree",
        ["font-heading"] = "Figtree",
        ["text-primary"] = "#161A26",
        ["text-secondary"] = "#161A26",
        ["text-tertiary"] = "#5C6478",
        ["text-quaternary"] = "#5C6478",
    });

    private Audio Audio { get; } = new(app);

    private readonly ClientReactive<string?> _problem = new(null);

    private string UserId => app.SessionIdentity.UserId ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException or MailException)
            {
                _problem.Value = args.Exception.Message;
                return;
            }

            // Only the kind of failure: its text can hold words of somebody's mail
            Log.Instance.Error($"A press failed on the page of user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn\u2019t work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The page opens without the database. Nothing that costs money runs until a count can be saved
            PrepareTablesAsync().ObserveInBackground();
            _sample = LoadSampleAsync();

            // A deletion that this instance does not hear of still holds: the statements that save check the mark in the database
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
        });

        app.OnClientJoined(async (context, _) => await ArriveAsync(context));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context)
    {
        var client = context.ClientSessionId;
        _isGuest.SetFor(client, context.IsAnonymous);
        _signedIn = context.Email?.Address?.Trim().ToLowerInvariant() ?? _signedIn;

        // The page opens on the sample mailbox at once, and the join does not wait for the database
        var turn = _turns.Begin(PageOf(client));
        await ShowSampleAsync(client);
        ShowMineOnArrivalAsync(client, context.UserId, turn).ObserveInBackground(e => Log.Instance.Error($"The mailbox of user {context.UserId} could not be opened on arrival: {e.GetType().Name}"));
        ZoneAsync(client).ObserveInBackground(e => Log.Instance.Debug($"The time zone of a page of user {context.UserId} was not read: {e.GetType().Name}"));
    }

    /// <summary>Asks the page which time zone its person is in. Days begin at their midnight, not Greenwich's: a limit that is "today" in the evening in California is not tomorrow.
    /// A page that does not answer leaves the clock as it was.</summary>
    private async Task ZoneAsync(int client)
    {
        var id = await ClientFunctions.GetTimezoneAsync(client).WaitAsync(TimeSpan.FromSeconds(5));

        if (id is not { Length: > 0 and <= 64 } || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) || zone.Equals(_zone))
        {
            return;
        }

        _zone = zone;
        Refresh(_box);
        Changed();
    }

    private static string PageOf(int client) => string.Create(CultureInfo.InvariantCulture, $"page-{client}");

    private static string NewId() => RandomNumberGenerator.GetString(Letters, 14);
}
