return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Each person has an instance of their own: games, lessons and progress are theirs. Challenges are rows in the
// app database, so a friend's instance reads the one a link names.
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters(string? Challenge = null, string? Duel = null);

[App]
[PersonalData("ratings", "user_id")]
[PersonalData("players", "user_id")]
[PersonalData("used", "user_id")]
[PersonalData("challenges", "author_id")]
public partial class ChessApp(IApp<SessionIdentity, ClientParameters> app)
{
    // Night (the default) and Terminal use the dark scheme, Paper the light one. Both are line-free: no borders, only light.
    private UI UI { get; } = new(app, new IkonTheme
    {
        ["background"] = "stone-100",
        ["foreground"] = "stone-900",
        ["card"] = "stone-50",
        ["muted-foreground"] = "stone-500",
        ["border"] = "transparent",
        ["primary"] = "cyan-700",
        ["radius"] = "rounded-2xl",
        DarkMode = new IkonTheme
        {
            ["background"] = "neutral-950",
            ["foreground"] = "zinc-100",
            ["card"] = "neutral-900",
            ["muted-foreground"] = "zinc-500",
            ["border"] = "transparent",
            ["primary"] = "zinc-100",
            ["text-secondary"] = "zinc-400",
        },
    });

    private readonly PersistentUserReactive<Profile> _profile = new(new Profile(), key: "profile");

    // A game is a mutable object, so every change bumps this and every render that shows a game reads it.
    private readonly UserReactive<int> _rev = new(0);
    private readonly UserReactive<Game?> _freeGame = new(null);
    private readonly PersistentUserReactive<SavedGame?> _savedGame = new(null, key: "saved-game");
    private readonly UserReactive<Game?> _lessonGame = new(null);
    private readonly ClientReactive<ChallengeState?> _challenge = new(null);
    private readonly ClientReactive<string?> _shareLink = new(null);
    private readonly ClientReactive<bool> _sharing = new(false);
    private readonly ClientReactive<string?> _problem = new(null);

    public async Task Main()
    {
        app.OnStarting(async () =>
        {
            await CreateTablesAsync();
            await CreateDuelTableAsync();
            await CreatePeopleTablesAsync();
        });

        app.OnClientJoined(async (ctx, parameters) =>
        {
            // First, because a duel joined from a link takes the person's game name
            await LoadPlayerAsync();
            _profile.Value = Keeping.Seen(_profile.Value, DateOnly.FromDateTime(DateTime.UtcNow));

            if (!string.IsNullOrWhiteSpace(parameters.Challenge))
            {
                await OpenChallengeAsync(parameters.Challenge.Trim());
            }

            if (!string.IsNullOrWhiteSpace(parameters.Duel))
            {
                await OpenDuelLinkAsync(parameters.Duel.Trim());
            }
            else if (_duelId.Value is { } duelId)
            {
                await RestoreDuelAsync(duelId);
            }

            await ApplyThemeAsync(_profile.Value.Theme);
            await LoadRatingsAsync();
            await RestoreFreeGameAsync();

            // Last, so that a lobby that can't be reached keeps nothing above from loading
            await ShowPresenceIfListedAsync();
        });

        UI.ActionFailedAsync += async args => _problem.Value = args.Exception is UserException || app.GlobalState.ServerRunType == ServerRunType.Local
            ? args.Exception is UserException ? args.Exception.Message : $"That didn't work: {args.Exception.Message}"
            : "That didn't work. Try again.";

        UI.Root([Page.Default], content: view =>
        {
            var profile = _profile.Value;
            var path = app.Navigation.CurrentPath ?? "/";
            var tab = path.StartsWith("/learn") ? "learn" : path.StartsWith("/you") ? "you" : "play";

            view.Column(["default", "min-h-screen", PageTone(profile.Theme)], content: view =>
            {
                view.Row([Layout.PageWidth, "flex items-center justify-between gap-4 py-3 flex-wrap"], content: view =>
                {
                    view.Text(["text-xl font-black tracking-tight text-foreground"], "see the game");
                    view.Tabs(
                        value: tab,
                        path: "/{value}",
                        listStyle: [Tabs.NavList, "w-auto border-0 gap-1"],
                        triggerStyle: [Tabs.NavTriggerMd, Pill],
                        tabs:
                        [
                            new TabItem("play", "Play"),
                            new TabItem("learn", "Learn"),
                            new TabItem("you", "You"),
                        ]);
                    view.Button([Button.GhostSm, "rounded-full text-muted-foreground"], text: "About", ariaLabel: "About the app, your game name and your data", onClick: OpenAboutAsync);
                });

                RenderAbout(view);
                RenderInvites(view);

                if (_problem.Value is { } problem)
                {
                    view.Column([Layout.PageWidth, "pb-0"], content: view =>
                    {
                        view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null);
                    });
                }

                if (_challenge.Value is { } challenge)
                {
                    view.NavOutlet(path: path, content: view => RenderChallenge(view, challenge));
                    return;
                }

                view.NavOutlet(path: path, content: view =>
                {
                    switch (tab)
                    {
                        case "learn":
                            RenderLearn(view, path);
                            break;
                        case "you":
                            RenderYou(view);
                            break;
                        default:
                            RenderPlay(view);
                            break;
                    }
                });
            });
        });
    }

    // Line-free controls: a soft filled pill, the chosen one solid.
    private const string Pill = "rounded-full border-0 px-4 py-2 font-semibold text-muted-foreground hover:text-foreground data-[state=active]:bg-foreground/10 data-[state=active]:text-foreground data-[state=on]:bg-foreground data-[state=on]:text-background";
    private const string PillGroup = "inline-flex flex-wrap gap-1 rounded-full bg-foreground/5 p-1 border-0";

    // A faint glow at the top of the page, in the player's light.
    private static string PageTone(string theme) => theme switch
    {
        "paper" => "bg-[radial-gradient(ellipse_at_top,var(--color-amber-50),var(--color-stone-100)_60%)]",
        "terminal" => "bg-[radial-gradient(ellipse_at_top,var(--color-green-950),var(--color-black)_60%)]",
        _ => "bg-[radial-gradient(ellipse_at_top,var(--color-neutral-800),var(--color-neutral-950)_60%)]",
    };

    // Old profiles stored the first light look as "ink"; it is Night now.
    private static string BoardTheme(string theme) => theme is "paper" or "terminal" ? theme : "night";

    private async Task ApplyThemeAsync(string theme)
    {
        await ClientFunctions.SetThemeAsync(theme == "paper" ? Theme.Light : Theme.Dark);
    }

    private void Bump() => _rev.Value++;

    private string Help(Game game) => game.Help;

    private void Fail(string message) => _problem.Value = message;
}
