return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per workshop (?room=), shared by its phones and wall screens. Without a room, the page goes to a new workshop.
public record SessionIdentity(string? Room);

/// <param name="Wall">Any value makes this a wall screen: the floor and the orders, large, with a voice and no controls.</param>
public record ClientParameters(string? Wall);

/// <summary>What a person said to the desk, and what it answered. The answer is null while it is being worked out.</summary>
/// <param name="Request">What it changed, for Undo.</param>
public sealed record Exchange(string Asked, string? Answer, Guid Request);

[App]
[PersonalData("sawdust_workshop", "owner_id")]
[PersonalData("sawdust_used", "user_id")]
public partial class SawdustApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghijkmnpqrstuvwxyz23456789";
    private const int RoomLength = 10;
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#EFE9DF",
        ["foreground"] = "#1F1B17",
        ["card"] = "#FBF9F5",
        ["card-foreground"] = "#1F1B17",
        ["muted"] = "#E5DDD0",
        ["muted-foreground"] = "#655C52",
        ["border"] = "#D3C8B8",
        ["primary"] = "#1F1B17",
        ["primary-foreground"] = "#FBF9F5",
        ["destructive"] = "#B3301A",
        ["font-sans"] = "Hanken Grotesk",
        ["font-body"] = "Hanken Grotesk",
        ["font-heading"] = "Hanken Grotesk",
        ["text-primary"] = "#1F1B17",
        ["text-secondary"] = "#3B342D",
        ["text-tertiary"] = "#655C52",
        ["text-quaternary"] = "#655C52",
    });

    private Audio Audio { get; } = new(app);

    private readonly Lock _gate = new();
    private readonly Reactive<Factory> _factory = new(Rules.Opening);

    // When each order will be finished. The workshop is a simulation, so this holds until somebody changes something
    private readonly Reactive<IReadOnlyDictionary<int, int?>> _ready = new(new Dictionary<int, int?>());

    // Factory minutes in a second
    private readonly Reactive<int> _speed = new(1);

    private readonly ClientReactive<Exchange?> _exchange = new(null);
    private readonly ClientReactive<string?> _problem = new(null);

    // Only the latest request can be undone, by the person who made it
    private readonly Reactive<Changes?> _latest = new(null);

    // The UTC day on which this person used up what the desk hears in a day. The day is kept with it, so that the bar is back the next day
    private readonly ClientReactive<DateOnly?> _enoughOn = new(null);

    // The page pressed the microphone, which was counted, and its words have not come yet
    private readonly ClientReactive<bool> _heard = new(false);

    // Goes up when a workshop or a person's data is deleted. A request to the desk that began before then changes nothing after it
    private int _deletions;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Who did something: the person for the day's counts, and the page for what only they are told.</summary>
    private readonly record struct By(string UserId, int Client);

    private static By Me => new(ReactiveScope.UserId, ReactiveScope.ClientId);

    private string Room => app.SessionIdentity.Room ?? "";
    private string RoomTag => Limits.Tag(Room);
    private bool OnWall => app.Clients[ReactiveScope.ClientId]?.Parameters.Wall is { Length: > 0 };

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is RefusedException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A UI action failed in workshop {RoomTag}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        if (Room.Length > 0)
        {
            await CreateTablesAsync();

            // A new workshop opens with a plan that was made beforehand, so that opening a page starts no AI
            if (!await LoadAsync())
            {
                _proposal.Value = OpeningProposal();
            }

            _ready.Value = Simulation.Forecast(_factory.Value);
            WorkAsync().ObserveInBackground();
        }

        app.OnClientJoined(async context =>
        {
            if (Room.Length == 0)
            {
                await ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = RandomNumberGenerator.GetString(Letters, RoomLength) }), context.ClientSessionId);
            }
            else if (app.Clients[context.ClientSessionId]?.UserId is { Length: > 0 } userId)
            {
                // Not awaited, so the page does not wait for the database
                ShowWhetherDeskListensAsync(context.ClientSessionId, userId).ObserveInBackground();
            }
        });

        app.OnStopping(async () => await SaveAsync());
        UI.Root([Page.Default], content: Render);
    }

    private async Task ShowWhetherDeskListensAsync(int client, string userId)
    {
        try
        {
            if (await WhyNoDeskAsync(userId) != null)
            {
                _enoughOn.SetFor(client, Today);
            }
        }
        catch (Exception e)
        {
            // The desk counts again with the first thing the person says, and refuses then
            Log.Instance.Warning($"Workshop {RoomTag} could not read what a person has used today: {e.GetType().Name}");
        }
    }

    /// <summary>The workshop goes on while somebody watches, and stands still otherwise.</summary>
    private async Task WorkAsync()
    {
        using var timer = new PeriodicTimer(Tick);
        var sinceSaved = 0;

        while (await timer.WaitForNextTickAsync())
        {
            if (_speed.Value == 0 || !app.Clients.Any())
            {
                continue;
            }

            try
            {
                var packed = Work(_speed.Value);

                foreach (var order in packed)
                {
                    Announce($"Order {order.Number} for {order.Customer} is packed.");
                }

                if (++sinceSaved >= SecondsBetweenSaves)
                {
                    sinceSaved = 0;
                    await SaveAsync();
                }
            }
            catch (Exception e)
            {
                // The next tick tries again from the same minute
                Log.Instance.Error($"Workshop {RoomTag} did not move on: {e.GetType().Name} at {e.StackTrace}");
            }
        }
    }

    /// <returns>The orders that were finished meanwhile.</returns>
    private IReadOnlyList<Order> Work(int minutes)
    {
        lock (_gate)
        {
            var before = _factory.Value;
            _factory.Value = Rules.Tidy(Simulation.Run(before, minutes));
            return [.. _factory.Value.Orders.Where(o => !o.IsOpen && before.Find(o.Number) is { IsOpen: true })];
        }
    }

    /// <summary>
    /// The one way to change the books, for the desk, the planner's approved plan and the buttons.
    /// </summary>
    /// <param name="request">Changes of one request are undone together.</param>
    /// <param name="by">Who asked for it. The first person to change a new workshop becomes its owner.</param>
    /// <param name="isFirst">Whether the request has changed nothing before this.</param>
    /// <param name="deletions"><see cref="_deletions"/> when the request began, for a request that takes long.</param>
    /// <exception cref="RefusedException">The workshop or the person's data was deleted since the request began.</exception>
    private Factory Change(Func<Factory, Factory> change, Guid request, By by, bool isFirst = true, int? deletions = null)
    {
        Factory before, after;

        lock (_gate)
        {
            if (deletions != null && deletions != _deletions)
            {
                throw new RefusedException("The workshop was deleted meanwhile, so nothing was written.");
            }

            before = _factory.Value;
            after = change(before);
            _factory.Value = after;

            if (!_isKept)
            {
                _isKept = true;
                _owner.Value = by.UserId;
            }

            _latest.Value = Changes.Next(_latest.Value, request, isFirst, before, after);
            _ready.Value = Simulation.Forecast(after);
        }

        SaveAsync().ObserveInBackground();
        Replan(by);
        return after;
    }

    private void Undo(Guid request)
    {
        lock (_gate)
        {
            if (_latest.Value is not { } latest || latest.Request != request)
            {
                throw new RefusedException("Somebody has made another change since, so this can't be undone.");
            }

            _factory.Value = latest.Left ?? _factory.Value;

            foreach (var (before, after) in latest.Steps.Reverse())
            {
                _factory.Value = Rules.Undo(_factory.Value, before, after);
            }

            _latest.Value = null;
            _ready.Value = Simulation.Forecast(_factory.Value);
        }

        _exchange.Value = null;
        SaveAsync().ObserveInBackground();
        Replan(Me);
    }

    private void StartOver()
    {
        var request = Guid.NewGuid();

        lock (_gate)
        {
            _latest.Value = new Changes(request, [], _factory.Value);
            _factory.Value = Rules.Opening;
            _purchase.Value = null;
            _proposal.Value = OpeningProposal();
            _ready.Value = Simulation.Forecast(_factory.Value);
        }

        _exchange.Value = new Exchange("Start over", "Done", request);
        SaveAsync().ObserveInBackground();
        Replan(null);
    }

    /// <summary>Deletes the workshop for everybody in it. Only the person who started it can.</summary>
    private async Task DeleteWorkshopAsync()
    {
        OnlyHumansAct.Require("delete the workshop");

        if (_owner.Value != ReactiveScope.UserId)
        {
            throw new RefusedException("Only the person who started this workshop can delete it.");
        }

        await _saving.WaitAsync();

        try
        {
            await DeleteRoomAsync();
            Forget();
        }
        finally
        {
            _saving.Release();
        }

        _exchange.Value = null;
    }

    /// <summary>Deletes every workshop that the person who presses has started. Today's counts stay.</summary>
    private async Task DeleteMineAsync()
    {
        OnlyHumansAct.Require("delete data");
        var userId = ReactiveScope.UserId;
        await _saving.WaitAsync();

        try
        {
            // A request of theirs that is still with the desk writes nothing after this, in whoever's workshop
            Interlocked.Increment(ref _deletions);
            await EraseAsync(userId, withCounts: false);

            if (_owner.Value == userId)
            {
                Forget();
            }
        }
        finally
        {
            _saving.Release();
        }

        _exchange.Value = null;
        _problem.Value = null;
    }

    /// <summary>Says something on the wall screens.</summary>
    private void Announce(string words)
    {
        if (app.Clients.Where(c => c.Parameters.Wall is { Length: > 0 }).Select(c => c.SessionId).ToArray() is { Length: > 0 } walls)
        {
            Speak(walls, words, AudioMixMode.Queue, "en");
        }
    }

    // Its provider keeps no lines and trains on none. What the desk says repeats names that people gave it
    private const SpeechGeneratorModel VoiceModel = SpeechGeneratorModel.AzureSpeechService;
    private const string Voice = "en-US-AvaMultilingualNeural";

    private void Speak(int[] clients, string words, AudioMixMode mode, string? language = null) =>
        Audio.Speak(MediaTargets.To(clients), words, new SpeechOptions { Voice = Voice, Model = VoiceModel, Language = language }, new PlayOptions { Slot = "speech", Mode = mode });
}
