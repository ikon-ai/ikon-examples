return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has an instance of their own: a spreadsheet is private, so nobody else is ever in the instance that reads it.
// Somebody who opens a shared story reads it in their own instance, which gets the story from the database and never the file.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);

/// <param name="Story">A story to read: one's own, or one that its owner gave a link.</param>
public record ClientParameters(string? Story = null);

[App]
[PersonalData("frontpage_story", "user_id")]
[PersonalData("frontpage_used", "user_id")]
public partial class FrontPageApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 14;

    // The colours of branding/brand.md, and of frontend-node/src/lib/frontpage/frontpage.css
    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#FFFFFF",
        ["foreground"] = "#111111",
        ["card"] = "#FFFFFF",
        ["muted"] = "#F3F2EE",
        ["muted-foreground"] = "#63615B",
        ["border"] = "#E3E1DA",
        ["primary"] = "#111111",
        ["primary-foreground"] = "#FFFFFF",
        ["font-sans"] = "Newsreader",
        ["font-body"] = "Inter",
        ["font-heading"] = "Inter Tight",
        ["text-primary"] = "#111111",
        ["text-secondary"] = "#111111",
        ["text-tertiary"] = "#63615B",
        ["text-quaternary"] = "#63615B",
    });

    private readonly ClientReactive<string?> _problem = new(null);

    private string UserId => app.SessionIdentity.UserId ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException or PressException)
            {
                _problem.Value = args.Exception.Message;
                return;
            }

            // Only the type of the exception is logged, because its message can hold words from a file
            Log.Instance.Error($"A press failed on the page of user {ReactiveScope.UserId}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            // The page opens without the database. Nothing that costs money runs until a count can be saved
            PrepareTablesAsync().ObserveInBackground();
            _samples = LoadSamplesAsync();

            // A deletion that this instance does not hear of still holds: the statement that saves a story checks the mark in the database
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context => Depart(context.ClientSessionId));
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;

        if (parameters.Story is { Length: > 0 } id)
        {
            await OpenStoryAsync(client, context.UserId, id);
            return;
        }

        // The page shows at once that a story is opening, and the join does not wait for the database
        var opening = new StoryPage(false, null, 0, null, "", false, false, false, false, "");
        _page.SetFor(client, opening);
        OpenFirstAsync(client, context.UserId, opening).ObserveInBackground(e => Log.Instance.Error($"The first story of user {context.UserId} could not be opened: {e.GetType().Name}"));
    }

    /// <summary>Somebody who has stories comes back to their newest one, and everybody else to a ready one. A database that is slow for two seconds is not waited for.</summary>
    private async Task OpenFirstAsync(int client, string userId, StoryPage opening)
    {
        string? newest = null;

        var began = DateTimeOffset.UtcNow;

        try
        {
            var mine = await ReadMineAsync(userId).WaitAsync(TimeSpan.FromSeconds(2));

            // A list that was read before "Delete my data" is not shown and not opened after it
            if (_keeping.IsForgottenSince(userId, began))
            {
                mine = [];
            }

            if (userId == UserId)
            {
                _mine.Value = mine;
            }

            newest = mine.FirstOrDefault()?.Id;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The stories of user {userId} could not be listed on arrival: {e.GetType().Name}");
            LoadMineAsync(userId).ObserveInBackground();
        }

        // Only a page that has done nothing in the meantime: one that has sent a file or opened a story stays where it is
        if (app.Clients[client] != null && ReferenceEquals(_page.ValueFor(client), opening) && _wait.ValueFor(client) == null)
        {
            await OpenStoryAsync(client, userId, newest ?? Samples.All[0].Id);
        }
    }

    private static string Short(string id) => Stored.Short(id);

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
