return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Without a room everybody fights the boss of the world, up to 16 in one arena. A room (?room=) has a boss of its own.
public record SessionIdentity(string? Room);

/// <param name="Card">The win that a shared link shows.</param>
/// <param name="Crowd">In a local run, so many computer fighters come along, to see what a full arena is like.</param>
public record ClientParameters(string? Card = null, int? Crowd = null);

[App]
[PersonalData("grudge_person", "user_id")]
[PersonalData("grudge_winner", "user_id")]
[PersonalData("grudge_habit", "user_id")]
[PersonalData("grudge_used", "user_id")]
public partial class GrudgeApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int IdLength = 9;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#CFEDE4",
        ["foreground"] = "#2B1B4D",
        ["card"] = "#FFF9F0",
        ["popover"] = "#FFF9F0",
        ["muted"] = "#F3E6DC",
        ["muted-foreground"] = "#66557F",
        ["border"] = "#DCCBD6",
        ["primary"] = "#4B2E83",
        ["primary-foreground"] = "#FFF9F0",
        ["radius"] = "rounded-2xl",
        ["font-sans"] = "Bricolage Grotesque",
        ["font-body"] = "Bricolage Grotesque",
        ["font-heading"] = "Bricolage Grotesque",
        ["text-primary"] = "#2B1B4D",
        ["text-secondary"] = "#2B1B4D",
        ["text-tertiary"] = "#66557F",
        ["text-quaternary"] = "#66557F",
    });

    private Audio Audio { get; } = new(app);

    /// <summary>What is known about the arena beside the fight itself, which goes to the pages on its own way.</summary>
    /// <param name="Rounds">Rounds that this form has won.</param>
    private sealed record Stand(int No, Plan Plan, int Rounds, BossMode Mode, IReadOnlyList<Arena.Person> People, int Mood, Deal Deal);

    /// <summary>How the last round ended.</summary>
    /// <param name="CardId">The link to a win, or null after a loss and until it is kept.</param>
    private sealed record Result(bool IsWon, int No, string Title, int Seconds, IReadOnlyList<Arena.Person> People, string? CardId, IReadOnlyList<Habit> Habits);

    private readonly Arena _arena = new(Plan.First);

    // These hold user ids and counts, which are not for the other pages
    [ServerOnly]
    private readonly Reactive<Stand> _stand = new(new Stand(1, Plan.First, 0, BossMode.Preens, [], 0, Deal.None));

    [ServerOnly]
    private readonly Reactive<Result?> _result = new(null);

    // What he is saying
    private readonly Reactive<string> _line = new("");
    private readonly UserReactive<bool> _isMuted = new(false);
    private readonly ClientReactive<string> _nameDraft = new("");
    [ServerOnly]
    private readonly ClientReactive<Card?> _card = new(null);

    private readonly ClientReactive<Dialog> _dialog = new(Dialog.None);

    [ServerOnly]
    private readonly ClientReactive<IReadOnlyList<Chapter>?> _story = new(null);

    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<string> _newRoom = new("");

    private enum Dialog
    {
        None,
        Friends,
        Story,
        Settings,
        Forget,
    }

    private bool InRoom => app.SessionIdentity.Room is { Length: > 0 };

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed in room {app.SessionIdentity.Room}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(async () =>
        {
            await CreateTablesAsync();
            await OpenRoundAsync();
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => { });
            Task.Run(RunArenaAsync).ObserveInBackground();
        });

        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));
        app.OnClientLeft(async context =>
        {
            _arena.Leave(context.ClientSessionId);
            LetWaitingIn();
            Show();
        });
        app.OnMessage<FightInput>(async (input, client) => _arena.Hear(client, input));

        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        var client = context.ClientSessionId;

        if (parameters.Card is { Length: > 0 and <= 40 } id)
        {
            try
            {
                _card.SetFor(client, await FindCardAsync(id));
            }
            catch (Exception e)
            {
                // He can be fought all the same
                Log.Instance.Error($"The card {id} could not be read: {e}");
            }
        }

        if (_card.ValueFor(client) == null)
        {
            await EnterAsync(client, context.UserId, context.Locale);
        }

        if (parameters.Crowd is > 0 and var crowd && app.GlobalState.ServerRunType == ServerRunType.Local)
        {
            _arena.AddCrowd(crowd);
            Show();
        }
    }

    private async Task EnterAsync(int client, string userId, string locale)
    {
        var askedAt = DateTimeOffset.UtcNow;
        PersonRow? known = null;

        try
        {
            known = await FindPersonAsync(userId);
        }
        catch (Exception e)
        {
            // The fight goes on with a nickname
            Log.Instance.Warning($"The name of user {userId} could not be read: {e.Message}");
        }

        // Whoever left while their name was read would stand in the arena for ever
        if (app.Clients[client] == null)
        {
            return;
        }

        known = _keeping.IsForgotten(userId, askedAt) ? null : known;

        // The name in the table was checked before it was kept
        var name = known is { Name.Length: > 0 } ? known.Name : Words.Nickname(userId, _arena.People.Select(p => p.Name));
        _isMuted.SetFor(userId, known?.IsMuted ?? false);
        _nameDraft.SetFor(client, known?.Name ?? "");
        _names[client] = name;

        if (_arena.Join(client, userId, name))
        {
            GreetAsync(userId, name, locale).ObserveInBackground();
        }

        Show();
    }

    private readonly ConcurrentDictionary<int, string> _names = new();

    /// <summary>Somebody who came to a full arena gets the place of whoever leaves.</summary>
    private void LetWaitingIn()
    {
        foreach (var gone in _names.Keys.Where(c => app.Clients[c] == null))
        {
            _names.TryRemove(gone, out _);
        }

        foreach (var (client, name) in _names)
        {
            if (app.Clients[client] is { } waiting)
            {
                _arena.Join(client, waiting.UserId, name);
            }
        }
    }

    /// <summary>Shows everybody who is there and how he feels.</summary>
    private void Show() => _stand.Update(s => s with { Mode = _arena.Boss.Mode, People = _arena.People, Mood = _mood, Deal = _deal });

    private static string NewId() => RandomNumberGenerator.GetString(Letters, IdLength);
}
