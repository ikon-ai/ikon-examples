return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// Every person has a tree of their own, kept by a crew of their own; the gallery is what they share
public record SessionIdentity([property: FromIkon(IkonIdentity.UserId)] string? UserId);
public record ClientParameters();

/// <summary>What the master says when asked how the tree stands.</summary>
public sealed record Verdict(string Praise, string Fault, string ForTheCutter, string ForTheWirer);

// A deleted account takes its tree and the trees it shared with it
[PersonalData("own_trees", "user_id")]
[PersonalData("shared_trees", "maker_id")]
[PersonalData("garden_used", "user_id")]
[App]
public partial class GardenApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Person = "You";
    private const string Cutter = "Kenji";
    private const string Wirer = "Aiko";
    private const string Keeper = "Hana";
    private const string Master = "Sensei";
    private const string Visitor = "Visitor";

    // The tree does not wait for anyone: a day passes on every tick of the clock, or three when fast
    private const int FastDays = 3;
    private const int LongestRunDays = 600;
    private const int MasterEveryDays = 45;
    private const int SaveEveryDays = 40;

    // An agent that just finished is left alone for this many ticks, so its last change shows before the next
    private const int RestTicks = 2;
    // Each agent's colour, on the tree and in the list
    private static readonly Dictionary<string, string> Colours = new()
    {
        [Cutter] = "#B4533C",
        [Wirer] = "#B07A2A",
        [Keeper] = "#4F7D95",
        [Master] = "#6D5A86",
        [Visitor] = "#4B8076",
    };

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F3EBE0",
        ["foreground"] = "#2B2420",
        ["card"] = "#FBF7F1",
        ["muted"] = "#E8DDCF",
        ["muted-foreground"] = "#6E6258",
        ["border"] = "#D9CBBA",
        ["primary"] = "#2B2420",
        ["primary-foreground"] = "#FBF7F1",
        ["font-sans"] = "Poppins",
        ["font-body"] = "Poppins",
        ["font-heading"] = "Poppins",
    });

    private ClientProfiles Profiles { get; } = new(app);

    private readonly Bonsai _tree = new();
    private readonly Reactive<Crew?> _crew = new(null);
    private readonly Reactive<string?> _crewProblem = new(null);
    private readonly Reactive<GuestBrain?> _guest = new(null);
    private readonly ConcurrentDictionary<string, int> _rested = new();
    private readonly SemaphoreSlim _starting = new(1, 1);
    private readonly Reactive<(Verdict Words, DateTimeOffset At)?> _verdict = new(null);
    private readonly Reactive<bool> _asking = new(false);
    private readonly Reactive<bool> _running = new(false);
    private readonly Reactive<bool> _fast = new(false);

    // The tree that a new tree or a fork replaced, kept until the next replacement or a restart
    private readonly Reactive<(string Saved, string Name, string? ForkOf)?> _replaced = new(null);
    private string _owner = Keeping.Nobody;

    // The UTC day on which the crew's limit was found to be used up. It is kept so that the database is not asked again on every tick
    private readonly Reactive<DateOnly?> _restingOn = new(null);
    private int _runDays;
    private int _savedDay;

    // What went wrong, or what was just done, for this client, shown until they dismiss it
    private readonly ClientReactive<string?> _problem = new(null);
    private readonly ClientReactive<string?> _notice = new(null);
    private readonly ClientReactive<bool> _menuOpen = new(false);
    private readonly ClientReactive<bool> _inviting = new(false);
    private readonly ClientReactive<bool> _cinema = new(false);
    private readonly ClientReactive<bool> _sound = new(true);

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed on the page of {_owner}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        UI.Root([Page.Default], content: Render);
        app.OnStarting(async () =>
        {
            await CreateTablesAsync();
            SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => ReadSharedAgainAsync().ObserveInBackground(ex => Log.Instance.Warning($"The instance of {_owner} could not read the shared trees again: {ex.Message}")));
        });

        app.OnClientJoined(async _ =>
        {
            try
            {
                await StartOnceAsync();
                _crewProblem.Value = null;
            }
            catch (Exception ex)
            {
                Log.Instance.Error($"Could not set up the tree of {_owner}: {ex}");
                _crewProblem.Value = "Something went wrong on our side. Open the page again in a moment.";
                return;
            }

            try
            {
                await OpenPathAsync(app.Navigation.CurrentPath ?? "/");
            }
            catch (Exception ex)
            {
                // A page that cannot open fails only this visit, so the instance keeps running. The address
                // of a shared tree is its key, so the log gets only the kind of page
                Log.Instance.Warning($"Could not open {Sharing.KindOfPage(app.Navigation.CurrentPath)} for the tree of {_owner}: {ex.GetType().Name}: {ex.Message}");
                _problem.Value = "That page could not be opened.";
            }
        });

        app.Navigation.PathChangedAsync += async args => await OpenPathAsync(args.Path);
    }

    // The first person to arrive becomes the instance's owner: their saved tree is planted, and their crew is opened
    private async Task StartOnceAsync()
    {
        await _starting.WaitAsync();

        try
        {
            if (_crew.Value is not null)
            {
                return;
            }

            _owner = ReactiveScope.UserIdOrNull is { Length: > 0 } user ? user : Keeping.Nobody;
            await LoadOwnAsync();
            _crew.Value = await OpenCrewAsync();
            Task.Run(() => ClockAsync(app.StoppingToken)).ObserveInBackground();
        }
        finally
        {
            _starting.Release();
        }
    }

    // A local run uses the deployed app's database, so its conversations are kept apart from the deployed ones
    private string Scope => $"{(app.GlobalState.ServerRunType == ServerRunType.Local ? "twin-local" : "twin")}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_owner)))[..12]}";

    private async Task<Crew> OpenCrewAsync()
    {
        const string world = "You tend a living bonsai with three trunks, and you tend it ahead of trouble: a small change today, before a branch sags or a trunk leans, is worth more than a large one after. "
            + "It grows every day whether you act or not. Wood and leaves have weight, more when it rains: "
            + "a branch sags under its load and snaps if the load is too much for its thickness, and a trunk whose crown hangs to one side is pulled over a little each day until it falls. "
            + "The tree grows thicker wood where it is strained, but only if it has leaves enough, so never strip it. Segments are named b<number>. "
            + "You are woken only when something on your list needs doing, and the list you are given is the tree as it is now, so what you did or found before does not matter. "
            + "Every time, act on everything on the list with your tools, without surveying first. Write nothing before or between the calls, and at the end reply in one short sentence of plain words, under fifteen words and without segment numbers, saying what you did and why. "
            + "A tip that is still outside after a bend needs another bend. A segment that is already gone was dealt with by someone else.";

        // The agents answer while the tree keeps growing, so they think with the quick model
        // The app wakes each agent when it has work. An agent that woke by itself would, when it is opened
        // after a restart, answer what its old conversation left unanswered, with real tools on the new tree
        var crew = Crew.For(app, Scope, new CrewOptions(Reasoning: new Reasoning(Capability.Quick), AgentOptions: new AgentOptions(WakeOnInput: false)));
        await crew.AddAsync(Cutter, $"You are Kenji, the cutter. Yours are: tips far outside the shape, foliage below the bare-trunk height, and trunks that strain or are being pulled over, whose load you take off on the side they lean to, one small branch at a time. Cut several segments in one call, and prefer the cut that removes least. Pinch every growing tip that is close to the edge, all in one call: a pinched tip stops for 80 days, which is what keeps the tree in shape without losing leaves. {world}",
            Tool.From(new Eyes(_tree), new Shears(_tree, Cutter)));
        await crew.AddAsync(Wirer, $"You are Aiko, the wirer. Yours are: branches that carry more than half of what they can or are close to snapping, which you wire and raise 10 to 20 degrees so the wire carries them, and tips outside the shape, which you bend back in: 25 degrees at a time, down or up as each is listed, all that go the same way in one call. You never cut. {world}",
            Tool.From(new Eyes(_tree), new Wire(_tree, Wirer)));
        await crew.AddAsync(Keeper, $"You are Hana, the keeper. You water the pot when the soil is dry and it is not raining. {world}",
            Tool.From(new Eyes(_tree), new Can(_tree, Keeper)));
        await crew.AddAsync(Master, "You are the bonsai master. You look at the tree and judge it: what is good, what is wrong, and one instruction each for the cutter and the wirer. The tree grows by itself, so never ask for growth: ask only for what a cut or a bend can do, or for nothing. A bonsai is kept full: never ask for a hard cut, and ask for no cut at all when it has fewer than 30 pads. At most fifteen words in each field, in plain words without segment numbers. You change nothing yourself.",
            Tool.From(new Eyes(_tree)));

        // The app runs no model for this agent. A person's own agent takes its place, through the address on the page
        var visitor = await crew.AddAsync(Visitor, $"You are a visiting bonsai artist with every tool. Help where the tree needs it most. {world}",
            Tool.From(new Eyes(_tree), new Shears(_tree, Visitor), new Wire(_tree, Visitor), new Can(_tree, Visitor)));

        // What an agent remembers is of the tree as it was when the app last ran, and the tree has been
        // planted anew since: every agent starts a fresh conversation with it
        foreach (var agent in crew.Agents.Value.ToList())
        {
            await agent.ResetAsync();
        }

        var guest = Brain.Guest(app, visitor.Tools, Visitor, key: app.GlobalState.ServerRunType == ServerRunType.Local ? $"twin-local-visitor-{_owner}" : null);
        await visitor.UseBrainAsync(guest);
        _guest.Value = guest;
        return crew;
    }

    private async Task ClockAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await TickAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log.Instance.Error($"The tree of {_owner} stopped growing after an error: {ex}");
                _running.Value = false;
            }
        }
    }

    private async Task TickAsync()
    {
        if (!_running.Value || _crew.Value is not { } crew)
        {
            return;
        }

        // Nobody is watching, or the run has gone on long enough: the tree waits, so no model calls are paid for while nobody is there
        if (!app.GlobalState.GetHumanClients().Any() || _runDays >= LongestRunDays)
        {
            _running.Value = false;
            await SaveOwnAsync();
            return;
        }

        // The day waits while somebody is saving a branch or a trunk: an AI call takes seconds, and a day here lasts one second
        var shape = _tree.Shape();

        if (shape.Tipping.Count > 0 && crew.Find(Cutter)!.Working.Value || shape.Heavy.Count > 0 && crew.Find(Wirer)!.Working.Value)
        {
            return;
        }

        for (var day = 0; day < (_fast.Value ? FastDays : 1); day++)
        {
            _tree.Grow();
            _runDays++;
        }

        await AfterGrowthAsync(crew);

        if (_tree.Day.Value - _savedDay >= SaveEveryDays)
        {
            await SaveOwnAsync();
        }
    }

    // Wakes each agent that is free and has work
    private async Task AfterGrowthAsync(Crew crew)
    {
        var shape = _tree.Shape();
        // An agent can cut between the reading of the shape and of this list, so the shape may name a limb that is gone
        var limbs = _tree.Limbs().ToDictionary(limb => limb.Id);
        var sky = _tree.Sky.Value;
        var far = shape.Outside.Count(id => limbs.TryGetValue(id, out var limb) && limb.Outside >= Bonsai.FarOutside);

        if (far + shape.Low.Count + shape.Tipping.Count + shape.Near.Count + shape.Watch.Count(id => limbs.TryGetValue(id, out var limb) && limb.Parent < 0) > 0)
        {
            await WakeAsync(crew, Cutter, () => $"Act now on what is yours.\n{_tree.Survey(Work.Cutting)}");
        }

        if (shape.Heavy.Count + shape.Outside.Count - far + shape.Watch.Count(id => limbs.TryGetValue(id, out var limb) && limb.Parent >= 0) > 0)
        {
            await WakeAsync(crew, Wirer, () => $"Act now on what is yours.\n{_tree.Survey(Work.Wiring)}");
        }

        if (sky.Soil < 0.35 && !sky.Raining)
        {
            await WakeAsync(crew, Keeper, () => $"The soil is {sky.Soil * 100:0}% wet and it is not raining. Water the pot.");
        }

        // Woken only once somebody has joined, or the agent would wait on a turn nobody answers
        if (_guest.Value?.LastSeen.Value is not null && shape.Outside.Count + shape.Heavy.Count + shape.Tipping.Count > 0)
        {
            await WakeAsync(crew, Visitor, () => $"Act now where the tree needs it most.\n{_tree.Survey()}");
        }

        if (_tree.Day.Value / MasterEveryDays > (_tree.Day.Value - (_fast.Value ? FastDays : 1)) / MasterEveryDays && !_asking.Value && await MayThinkAsync())
        {
            AskMasterAsync(crew).ObserveInBackground(ex => Log.Instance.Warning($"The master did not answer {_owner} on day {_tree.Day.Value}: {ex.Message}"));
        }
    }

    private async Task WakeAsync(Crew crew, string name, Func<string> work)
    {
        var agent = crew.Find(name)!;

        if (agent.Working.Value)
        {
            _rested[name] = 0;
            return;
        }

        if (_rested.AddOrUpdate(name, 1, (_, ticks) => ticks + 1) <= RestTicks)
        {
            return;
        }

        // The visitor is the person's own agent, which the app pays nothing for
        if (name != Visitor && !await MayThinkAsync())
        {
            return;
        }

        _rested[name] = 0;
        await agent.TellAsync(work());
        agent.Wake();
    }

    /// <summary>Counts one more turn of the crew for the person today. False when the day is used up, and when it could not be counted.</summary>
    private async Task<bool> MayThinkAsync()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        if (_restingOn.Value == today)
        {
            return false;
        }

        try
        {
            _restingOn.Value = await WhyNotUseAsync(Paid.Turn) is null ? null : today;
            return _restingOn.Value is null;
        }
        catch (DbException ex)
        {
            // A turn that can't be counted is not taken, because it would cost money without a limit. The next tick tries again
            Log.Instance.Warning($"A turn of the crew of {_owner} could not be counted: {ex.Message}");
            return false;
        }
    }

    // The master's verdict is shown, and its instructions go to the two who can act on them
    private async Task AskMasterAsync(Crew crew)
    {
        using var asking = _asking.AsToken();
        var verdict = await crew.Find(Master)!.AskAsync<Verdict>($"How does the tree stand today?\n{_tree.Survey()}");
        _verdict.Value = (verdict, DateTimeOffset.UtcNow);

        foreach (var (name, words) in new[] { (Cutter, verdict.ForTheCutter), (Wirer, verdict.ForTheWirer) })
        {
            if (!await MayThinkAsync())
            {
                return;
            }

            var agent = crew.Find(name)!;
            await agent.TellAsync($"The master says to you: {words}");
            agent.Wake();
        }
    }

    // The tree in the pot was replaced, by a new one or by a fork: the run stops and the crew starts afresh with it
    private async Task ReplantedAsync(Crew crew)
    {
        _running.Value = false;
        await crew.StopAsync();
        _runDays = 0;
        _verdict.Value = null;
        foreach (var agent in crew.Agents.Value.ToList())
        {
            await agent.ResetAsync();
        }

        await SaveOwnAsync();
    }

    private async Task NewTreeAsync(Crew crew)
    {
        // Kept before anything that can fail, so a replacement that stops halfway can still be taken back
        _keeping.Act();
        _replaced.Value = Kept();
        _tree.Reset();
        _name.Value = FirstName;
        _forkOf.Value = null;
        await ReplantedAsync(crew);
    }

    // The tree as it stands, so that one press can bring it back after it is replaced
    private (string Saved, string Name, string? ForkOf) Kept() => (_tree.Save(), _name.Value, _forkOf.Value);

    private async Task BringBackAsync(Crew crew)
    {
        if (_replaced.Value is not { } replaced)
        {
            return;
        }

        // The tree in the pot now is kept in its turn, so the same press swaps the two back
        _keeping.Act();
        _replaced.Value = Kept();
        _tree.Become(Bonsai.Load(replaced.Saved));
        _name.Value = replaced.Name;
        _forkOf.Value = replaced.ForkOf;
        await ReplantedAsync(crew);
        _notice.Value = "Your earlier tree is back";
    }

    private async Task ToggleRunAsync()
    {
        _keeping.Act();
        _runDays = 0;
        _running.Value = !_running.Value;

        if (!_running.Value)
        {
            await SaveOwnAsync();
        }
    }

    private static string ColourOf(string who) => Colours.GetValueOrDefault(who, "#7B7067");

    // The words shown over the tree where something happened
    private static string? LabelOf(Mark mark) => mark.What switch
    {
        "cut" => $"{mark.Who} cut a branch",
        "pinch" => $"{mark.Who} pinched a tip",
        "bend" => $"{mark.Who} wired a branch",
        "water" => $"{mark.Who} watered",
        "snap" => "A branch snapped",
        "fell" => "A trunk fell",
        _ => null,
    };
}
