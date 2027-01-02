return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per board (?room=), shared by everyone who has its link. Without a room, the page goes to a new board.
public record SessionIdentity(string? Room);

/// <param name="Lesson">A lesson that a link opens.</param>
/// <param name="Wall">Any value makes this the big screen of a room. The teacher is then heard from it only.</param>
public record ClientParameters(string? Lesson, string? Wall);

public enum Phase
{
    /// <summary>Nothing has been asked.</summary>
    Home,

    /// <summary>The teacher works out what to say.</summary>
    Thinking,
    Teaching,

    /// <summary>The learner has something to do with the drawing.</summary>
    YourTurn,
    Paused,
    Done,
}

/// <summary>What is on the board.</summary>
/// <param name="Number">Tells this drawing from the ones before it.</param>
/// <param name="Shown">The parts that have been drawn.</param>
public sealed record Drawing(int Number, Scene? Scene, IReadOnlySet<string> Shown);

// Deleting an account deletes its shelf. The copies that others have of its lessons and the voices go in EraseUserDataAsync
[PersonalData("chalk_lesson", "user_id")]
[App]
public partial class ChalkApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghijkmnpqrstuvwxyz23456789";
    private const int RoomLength = 10;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#5463A0",
        ["foreground"] = "#FFFDF8",
        ["card"] = "#FFFDF8",
        ["card-foreground"] = "#23283F",
        ["popover"] = "#FFFDF8",
        ["popover-foreground"] = "#23283F",
        ["muted"] = "#ECE8F0",
        ["muted-foreground"] = "#5B6079",
        ["bg-tertiary"] = "#ECE8F0",
        ["bg-tertiary-hover"] = "#DFDAE6",
        ["border"] = "#D9D5E0",
        ["primary"] = "#FF9B85",
        ["primary-foreground"] = "#23283F",
        ["font-sans"] = "Albert Sans",
        ["font-body"] = "Albert Sans",
        ["font-heading"] = "Shantell Sans",
        ["text-primary"] = "#23283F",
        ["text-secondary"] = "#23283F",
        ["text-tertiary"] = "#5B6079",
        ["text-quaternary"] = "#5B6079",
    });

    private Audio Audio { get; } = new(app);

    private readonly Lock _gate = new();
    private readonly Reactive<Phase> _phase = new(Phase.Home);
    private readonly Reactive<Drawing> _drawing = new(new Drawing(0, null, new HashSet<string>()));

    // The question while the teacher thinks, and the title after that
    private readonly Reactive<string> _title = new("");
    private readonly Reactive<string> _goal = new("");
    private readonly Reactive<int> _cheers = new(0);
    private readonly Reactive<string> _note = new("");
    private readonly Reactive<string> _level = new(Steps.Levels[1]);
    private readonly Reactive<string?> _problem = new(null);

    // The link of the lesson on the board, once it is kept
    private readonly Reactive<string?> _lessonId = new(null);

    private readonly ClientReactive<IReadOnlyList<Kept>> _shelf = new([]);

    // The parts that a person has drawn a ring round
    private readonly ClientReactive<IReadOnlyList<string>> _ring = new([]);
    private readonly ClientReactive<bool> _isWall = new(false);

    /// <summary>An <see cref="Allowance"/> as the app's instances send it to each other. It follows the person to every board.</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Used(int Day, int Lessons, int Questions);

    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Used?> _used = new(null);

    private string _teacher = "";
    private string _opener = "";
    private IReadOnlyList<Lesson> _ready = [];
    private Dictionary<string, Scene> _previews = [];

    private string Room => app.SessionIdentity.Room ?? "";

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed at board {Room}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        var pictures = string.Join(", ", Scene.Pictures);
        _teacher = (await app.Files.Private.ReadTextAsync("teacher.md")).Replace("{{blocks}}", Blocks.Describe()).Replace("{{pictures}}", pictures);
        _opener = (await app.Files.Private.ReadTextAsync("opening.md")).Replace("{{pictures}}", pictures);
        _ready = await Task.WhenAll(ReadyLessons.Select(async id => JsonSerializer.Deserialize<Lesson>(await app.Files.Private.ReadTextAsync($"ready/{id}.json"))!));
        _previews = _ready.ToDictionary(l => l.Id, Preview);
        await CreateTableAsync();

        app.OnClientJoined(async (context, parameters) =>
        {
            if (Room.Length == 0)
            {
                await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = RandomNumberGenerator.GetString(Letters, RoomLength), lesson = parameters.Lesson }), context.ClientSessionId);
                return;
            }

            _isWall.SetFor(context.ClientSessionId, parameters.Wall is { Length: > 0 });
            await Task.WhenAll(LoadShelfAsync(context), _used.LoadForAsync(context.UserId));

            if (parameters.Lesson is { Length: > 0 } id && _phase.Value == Phase.Home)
            {
                await InviteToAsync(id);
            }
        });

        app.OnClientLeft(async context =>
        {
            LetGo(context.ClientSessionId);

            if (app.Clients.All(c => c.SessionId == context.ClientSessionId))
            {
                // Nobody is left to teach
                Pause();
            }
        });

        app.OnMessage<ChalkHello>(async (_, client) => await TellAsync(client));
        app.OnMessage<ChalkKnob>(async (knob, client) => await TurnAsync(knob, client));
        app.OnMessage<ChalkHand>(async (hand, client) =>
        {
            hand.Hand = client;
            await app.SendMessageAsync(hand, Others(client));
        });
        app.OnMessage<ChalkInk>(async (ink, client) => await DrawInkAsync(ink, client));

        UI.Root([Page.Default], content: Render);
    }

    private List<int> Others(int client) => [.. app.Clients.Ids.Where(id => id != client)];

    /// <summary>A classroom hears the teacher from its big screen, and friends in different places each hear their own.</summary>
    private MediaTargets Listeners()
    {
        var walls = app.Clients.Where(c => c.Parameters.Wall is { Length: > 0 }).Select(c => c.SessionId).ToArray();
        return walls.Length > 0 ? MediaTargets.To(walls) : MediaTargets.Everyone;
    }

    private async Task DrawInkAsync(ChalkInk ink, int client)
    {
        if (ink.Points.Count > 400 || _drawing.Value.Scene is not { } scene)
        {
            return;
        }

        ink.Hand = client;
        await app.SendMessageAsync(ink, Others(client));

        if (ink.IsDone)
        {
            _ring.SetFor(client, [.. ink.Parts.Intersect(scene.Parts).Take(4)]);
        }
    }
}
