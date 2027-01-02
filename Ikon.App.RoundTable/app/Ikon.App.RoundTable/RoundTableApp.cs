return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has a table of their own: a decision is private, so nobody else is ever in the instance that argues it.
// All of one person's pages share that instance, and so they show the same table.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Memo">A memo to read: one's own, or one that its owner gave a link.</param>
public record ClientParameters(string? Memo = null);

[App]
[PersonalData("roundtable_memo", "user_id")]
[PersonalData("roundtable_used", "user_id")]
public partial class RoundTableApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 12;

    // When the last page has been closed for this long, the table stops arguing: nobody is there to hear it
    private static readonly TimeSpan EmptyRoom = TimeSpan.FromSeconds(25);

    // The colours of branding/brand.md, and of frontend-node/src/lib/roundtable/palette.ts
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#14171C",
        ["foreground"] = "#F3E9D6",
        ["card"] = "#1C2027",
        ["muted"] = "#232832",
        ["muted-foreground"] = "#A39C8D",
        ["border"] = "#343A46",
        ["primary"] = "#D9A441",
        ["primary-foreground"] = "#14171C",
        ["font-sans"] = "Inter",
        ["font-body"] = "Inter",
        ["font-heading"] = "Sora",
        ["text-primary"] = "#F3E9D6",
        ["text-secondary"] = "#F3E9D6",
        ["text-tertiary"] = "#A39C8D",
        ["text-quaternary"] = "#A39C8D",
        ["radius"] = "rounded-xl",
    });

    private Audio Audio { get; } = new(app);

    private readonly ClientReactive<string?> _problem = new(null);

    // What is being typed. It is kept when the table refuses it, so that nobody types it twice
    private readonly ClientReactive<string> _say = new("");

    // The last page that left. Read and written with the gate held
    private object? _departure;

    private string UserId => app.SessionIdentity.UserId ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed at the table of user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The page opens without the database. Nothing that costs money runs until a count can be saved
            PrepareTablesAsync().ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        ListenToThePerson();
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;

        if (parameters.Memo is { Length: > 0 } memoId)
        {
            await OpenMemoPageAsync(client, context.UserId, memoId);
            return;
        }

        LoadMemosAsync(context.UserId).ObserveInBackground();
    }

    private void Depart(int client)
    {
        DropPresses(client);
        var departure = new object();
        int number;

        lock (_gate)
        {
            number = _number;
            _departure = departure;
        }

        CloseWhenEmptyAsync(number, departure).ObserveInBackground();
    }

    /// <summary>A reload comes back within moments. A table that stays empty stops, and its decision is not kept.</summary>
    /// <param name="departure">The page that left. A page that came back and left again has the whole time from the later departure.</param>
    private async Task CloseWhenEmptyAsync(int number, object departure)
    {
        await Task.Delay(EmptyRoom, app.StoppingToken);

        if (app.Clients.Any(c => c.Parameters.Memo is not { Length: > 0 }))
        {
            return;
        }

        lock (_gate)
        {
            // Only the debate that was running when the last page left. A later one has people of its own
            if (_departure != departure || _number != number || Now is not (Stage.Reading or Stage.Debate))
            {
                return;
            }

            Log.Instance.Debug($"The table of user {UserId} stopped because nobody was left at it");
            Clear();
        }
    }

    private static string Short(string id) => Stored.Short(id);

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
