return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has a room of their own: a rehearsal is private, so nobody else is ever in the instance that runs it.
// All of one person's pages share that instance, and so they show the same rehearsal.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Debrief">A debrief to read: one's own, or one that its owner gave a link.</param>
public record ClientParameters(string? Debrief = null);

[App]
[PersonalData("dryrun_rehearsal", "user_id")]
[PersonalData("dryrun_used", "user_id")]
public partial class DryRunApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 12;

    // When the last page has been closed for this long, a rehearsal that is going on ends and is kept as it stands
    private static readonly TimeSpan EmptyRoom = TimeSpan.FromSeconds(25);

    // The colours of branding/brand.md, and of frontend-node/src/lib/dryrun/palette.ts
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#EFEAE2",
        ["foreground"] = "#1C1F24",
        ["card"] = "#FAF8F4",
        ["muted"] = "#E6E0D6",
        ["muted-foreground"] = "#63676D",
        ["border"] = "#D6CFC3",
        ["primary"] = "#E8502A",
        ["primary-foreground"] = "#FFFFFF",
        ["font-sans"] = "Instrument Sans",
        ["font-body"] = "Instrument Sans",
        ["font-heading"] = "Instrument Sans",
        ["text-primary"] = "#1C1F24",
        ["text-secondary"] = "#1C1F24",
        ["text-tertiary"] = "#63676D",
        ["text-quaternary"] = "#63676D",
    });

    private Audio Audio { get; } = new(app);

    private readonly ClientReactive<string?> _problem = new(null);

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

            Log.Instance.Error($"A press failed in the room of user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The page opens without waiting for the database. Nothing that costs money runs until a count can be saved.
            // After a restart nothing of an earlier rehearsal is in memory, so the room starts empty
            _room.Value = RoomView.Empty;
            _tables = PrepareTablesAsync();
            _tables.ObserveInBackground();
            PlaySampleAsync(0, isHeard: false).ObserveInBackground();
        });

        // An instance that was cut off for a moment may not have heard of a deletion, so it asks the database then
        SomebodyForgotten.Subscribe(somebody => ForgetHere(somebody.UserId), onMissed: () => CheckForgottenAsync().ObserveInBackground());
        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        ListenToThePerson();
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        _isGuest.SetFor(client, context.IsAnonymous);

        if (parameters.Debrief is { Length: > 0 } id)
        {
            await OpenPageAsync(client, context.UserId, id);
            return;
        }

        LoadListAsync(context.UserId).ObserveInBackground();
    }

    private void Depart(int client)
    {
        DropEars(client);
        var departure = new object();
        int number;

        lock (_gate)
        {
            number = _number;
            _departure = departure;
        }

        CloseWhenEmptyAsync(number, departure).ObserveInBackground();
    }

    /// <summary>A reload comes back within moments. A rehearsal in a room that stays empty ends there, and its debrief is kept like any other.</summary>
    /// <param name="departure">The page that left. A page that came back and left again has the whole time from the later departure.</param>
    private async Task CloseWhenEmptyAsync(int number, object departure)
    {
        await Task.Delay(EmptyRoom, app.StoppingToken);

        if (app.Clients.Any(c => c.Parameters.Debrief is not { Length: > 0 }))
        {
            return;
        }

        lock (_gate)
        {
            // Ends only the rehearsal that was running when the last page left. Somebody is there for a later one
            if (_departure != departure || _number != number || Now != Stage.Live)
            {
                return;
            }
        }

        Log.Instance.Debug($"The rehearsal of user {UserId} ended because nobody was left in the room");
        await EndAsync(number, "You left, so the rehearsal ended here.");
    }

    private static string Short(string id) => Stored.Short(id);

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);

    private static string Seconds(double seconds) => seconds.ToString("0.0", CultureInfo.InvariantCulture);
}
