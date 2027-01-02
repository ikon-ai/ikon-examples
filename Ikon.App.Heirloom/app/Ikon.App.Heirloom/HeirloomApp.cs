return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has an instance of their own: a life story is private, so nobody else is ever in the instance that hears it.
// All of one person's pages share that instance. A reader of a shared book is in their own instance and gets the book from the database.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Book">An invitation to read somebody's book.</param>
/// <param name="Show">"sample" opens the sample book, and "sample-print" its printed pages.</param>
public record ClientParameters(string? Book = null, string? Show = null);

[App]
[PersonalData("heirloom_book", "user_id")]
[PersonalData("heirloom_said", "user_id")]
[PersonalData("heirloom_sentence", "user_id")]
[PersonalData("heirloom_question", "book_user_id")]
[PersonalData("heirloom_question", "asker_user_id")]
[PersonalData("heirloom_used", "user_id")]
public partial class HeirloomApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";

    // The colours of branding/brand.md. The palette steps are re-skinned so that classes can name them: blue-900 is the cloth of the cover,
    // amber-100 the wash behind the spoken words a sentence came from, red-700 the ribbon.
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F6F0E4",
        ["foreground"] = "#211D18",
        ["card"] = "#FCF8F0",
        ["muted"] = "#ECE4D3",
        ["muted-foreground"] = "#62594B",
        ["border"] = "#D9CFBB",
        ["primary"] = "#EBA51C",
        ["primary-foreground"] = "#211D18",
        ["blue-900"] = "#1F3A5F",
        ["blue-800"] = "#294A75",
        ["amber-100"] = "#FBE7B5",
        ["red-700"] = "#B5402A",
        ["font-sans"] = "Atkinson Hyperlegible",
        ["font-body"] = "Atkinson Hyperlegible",
        ["font-heading"] = "Fraunces",
        ["text-primary"] = "#211D18",
        ["text-secondary"] = "#211D18",
        ["text-tertiary"] = "#62594B",
        ["text-quaternary"] = "#62594B",
        ["radius"] = "rounded-xl",
    });

    private Audio Audio { get; } = new(app);

    private readonly ClientReactive<string?> _problem = new(null);

    // Everything of the person that is in memory is read and written with this held
    private readonly Lock _gate = new();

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

            Log.Instance.Error($"A press failed for user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = W("m.failed");
        };

        app.OnStarting(async () =>
        {
            // The page opens without the database. Nothing that costs money runs until a count can be saved
            PrepareAsync().ObserveInBackground();
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => RecheckForgottenAsync().ObserveInBackground());
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        ListenToTheTeller();
        UI.Root([Page.Default], content: Render);
    }

    private async Task PrepareAsync()
    {
        await PrepareTablesAsync();
        await LoadBookAsync(UserId);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;
        _isGuest.SetFor(client, context.IsAnonymous);

        if (parameters.Book is { Length: > 0 } invite)
        {
            await OpenSharedAsync(client, context.UserId, invite);
            return;
        }

        if (parameters.Show is "sample" or "sample-print")
        {
            _isSample.SetFor(client, true);
            _place.SetFor(client, parameters.Show == "sample" ? Place.Book : Place.Print);
        }

        // A book that could not be read when the instance started is read again for whoever comes
        bool isMissing;

        lock (_gate)
        {
            isMissing = !_desk.Value.IsLoaded && !_isLoading;
        }

        TakeBrowserTongueAsync(client).ObserveInBackground();

        if (isMissing)
        {
            LoadBookAsync(context.UserId).ObserveInBackground();
        }
        else
        {
            RefreshFamilyAsync(context.UserId).ObserveInBackground();
        }
    }

    /// <summary>A person who has not chosen a language and has no book gets the language of their browser, when it is one of the app's.</summary>
    private async Task TakeBrowserTongueAsync(int client)
    {
        string? asked;

        try
        {
            asked = await ClientFunctions.GetLanguageAsync(client).WaitAsync(TimeSpan.FromSeconds(4));
        }
        catch (Exception e)
        {
            // The page stays in English until the person chooses
            Log.Instance.Debug($"The browser of user {UserId} did not say its language: {e.GetType().Name}");
            return;
        }

        lock (_gate)
        {
            if (!_hasChosenTongue && _saids.Count == 0 && _sitting.Length == 0 && Tongues.Parse(asked) is var tongue && tongue != _tongue)
            {
                _tongue = tongue;
                ShowBook();
            }
        }
    }

    private void Depart(int client)
    {
        EndTakes(client);
        _reading.TryRemove(client, out _);
    }

    private static string Short(string id) => Stored.Short(id);

    private static string NewId(int length = 14) => RandomNumberGenerator.GetString(Letters, length);
}
