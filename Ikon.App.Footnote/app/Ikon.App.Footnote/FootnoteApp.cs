return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has an instance of their own: a document is private, so nobody else is ever in the instance that reads it.
// Somebody who opens a shared answer reads it in their own instance, which gets the answer from the database and never a document.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Answer">An answer to read: one's own, or one that its owner gave a link.</param>
public record ClientParameters(string? Answer = null);

[App]
[PersonalData("footnote_doc", "user_id")]
[PersonalData("footnote_answer", "user_id")]
[PersonalData("footnote_used", "user_id")]
public partial class FootnoteApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 14;

    // The colours of branding/brand.md, and of frontend-node/src/lib/footnote/footnote.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#EEF1EF",
        ["foreground"] = "#17211E",
        ["card"] = "#FFFFFF",
        ["popover"] = "#FFFFFF",
        ["muted"] = "#E3E8E5",
        ["muted-foreground"] = "#5E6B66",
        ["border"] = "#DCE2DF",
        ["primary"] = "#17211E",
        ["primary-foreground"] = "#FFFFFF",
        ["radius"] = "rounded-xl",
        ["font-sans"] = "Geist",
        ["font-body"] = "Geist",
        ["font-heading"] = "Geist",
        ["font-mono"] = "Geist Mono",
        ["text-primary"] = "#17211E",
        ["text-secondary"] = "#17211E",
        ["text-tertiary"] = "#5E6B66",
        ["text-quaternary"] = "#5E6B66",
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

            // Only the kind of failure: its text can hold words of a document or a question
            Log.Instance.Error($"A press failed on the page of user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The page opens without the database. Nothing that costs money runs until a count can be saved
            PrepareTablesAsync().ObserveInBackground();
            _samples = LoadSamplesAsync();

            // A deletion that this instance does not hear of still holds: the statements that save check the mark in the database
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });

            // A missed word about a link changes nothing that is saved: the page of a reader shows the answer until it is opened again
            AnswerGone.Subscribe(HearGone, onMissed: () => { });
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

        if (parameters.Answer is { Length: > 0 } id)
        {
            await OpenAnswerAsync(client, context.UserId, id, byLink: true);
            return;
        }

        // The page opens on the ready documents at once, and the join does not wait for the database
        var turn = Turn(client);
        await OpenSamplesAsync(client);
        OpenMineAsync(client, context.UserId, turn).ObserveInBackground(e => Log.Instance.Error($"The documents of user {context.UserId} could not be opened on arrival: {e.GetType().Name}"));
    }

    private static string Short(string id) => Stored.Short(id);

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
