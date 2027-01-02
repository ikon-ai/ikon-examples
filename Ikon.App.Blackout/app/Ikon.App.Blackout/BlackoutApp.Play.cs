/// <summary>The game at a table: what a page asks for, what the clock does, and what each page is shown.</summary>
public partial class BlackoutApp
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // A table that nobody is at keeps its game this long, so that a page that reloads finds it. The clock goes on meanwhile
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(40);

    // Pages for which the camera's eye is shut, so that they tap a thing in the list instead
    private readonly ConcurrentDictionary<int, bool> _blind = new();

    /// <summary>Whatever a page sends from the stage. It is a small message: what, and sometimes with what.</summary>
    private async Task ActAsync(string message)
    {
        JsonNode? node;

        try
        {
            node = JsonNode.Parse(message);
        }
        catch (JsonException)
        {
            return;
        }

        var with = node?["v"]?.GetValueKind() == JsonValueKind.String ? node["v"]!.GetValue<string>() : "";
        var shown = ShownMoment(node);
        _problem.Value = null;

        switch (node?["t"]?.GetValueKind() == JsonValueKind.String ? node["t"]!.GetValue<string>() : "")
        {
            case "sample":
                StartSample();
                break;
            case "photo":
                AddPhoto(with);
                break;
            case "look":
                await LookAtRoomAsync();
                break;
            case "out":
                LightsOut();
                break;
            case "scan":
                await ScanAsync(with, shown);
                break;
            case "tap":
                Tap(with, shown);
                break;
            case "code":
                Enter(with, shown);
                break;
            case "hint":
                GiveHint(TableOf(ReactiveScope.ClientId), ReactiveScope.UserId, before: null, shown);
                break;
            case "again":
                Again();
                break;
            case "leave":
                LeaveRoom();
                break;
            case "giveup":
                GiveUp();
                break;
            case "nocam":
                NoCamera();
                break;
        }
    }

    /// <summary>The place in the game that the page showed when the person pressed. Two people who press for the same lock, or a press that waited behind a scan, must not count for the lock after it.</summary>
    private static Moment? ShownMoment(JsonNode? node)
    {
        int? Number(string name) => node?[name]?.GetValueKind() == JsonValueKind.Number && node[name]!.AsValue().TryGetValue<int>(out var value) ? value : null;

        return Number("n") is { } number && Number("at") is { } at && Number("w") is { } wired ? new Moment(number, at, wired, node?["k"]?.GetValueKind() == JsonValueKind.True) : null;
    }

    private void StartSample()
    {
        var table = TableOf(ReactiveScope.ClientId);

        lock (table.Gate)
        {
            if (table.Game is { Phase: Phase.Play } || table.Stage == Stage.Looking)
            {
                throw new UserException("Somebody is already setting up or playing a game in this room.");
            }

            table.Clear();
            table.Things = Sample.Things;
        }

        Begin(table, ReactiveScope.UserId);
    }

    /// <summary>The lights go out on the room whose things have been found.</summary>
    private void LightsOut()
    {
        var table = TableOf(ReactiveScope.ClientId);

        lock (table.Gate)
        {
            if (table.Stage != Stage.Found)
            {
                return;
            }
        }

        Begin(table, ReactiveScope.UserId);
    }

    /// <summary>The same room again, with new locks.</summary>
    private void Again()
    {
        var table = TableOf(ReactiveScope.ClientId);

        lock (table.Gate)
        {
            if (table.Game is not { Phase: not Phase.Play })
            {
                return;
            }
        }

        Begin(table, ReactiveScope.UserId);
    }

    private void Begin(Table table, string starter)
    {
        var people = People(table);

        lock (table.Gate)
        {
            if (table.Game is { Phase: Phase.Play })
            {
                return;
            }

            Chain chain;

            try
            {
                chain = Chains.Build(table.Things, Random.Shared.Next());
            }
            catch (InvalidOperationException)
            {
                Log.Instance.Error($"No chain could be built from {table.Things.Count} things in {Place}");
                table.Clear();
                throw new UserException("This room gave no puzzle. Try other photos, or the sample room.");
            }

            table.Number++;
            table.Stage = Stage.Game;
            table.Game = new Game(table.Things, chain);
            table.Starter = starter;
            table.BeganAt = DateTimeOffset.UtcNow;
            table.Crew.Begin(people);
            table.Flash = null;
            table.IsEscapeLost = false;
            table.IsAnswering = false;
        }

        Log.Instance.Info($"A game began in {Place} with {table.Things.Count} things and {people.Length} people");
        Say(table, Intercom.Say(Cue.LightsOut, Random.Shared));
    }

    /// <summary>Back to the first screen. The things of the room are dropped.</summary>
    private void LeaveRoom()
    {
        var table = TableOf(ReactiveScope.ClientId);

        lock (table.Gate)
        {
            if (table.Game is { Phase: Phase.Play } || table.Stage == Stage.Looking)
            {
                return;
            }

            table.Clear();
        }

        _photos.TryRemove(ReactiveScope.ClientId, out _);
        Show(table);
    }

    private string? WhyNotGiveUp(Table table, string userId, int people) => table.Game is not { Phase: Phase.Play } ? "No game is on."
        : table.Starter != userId && people > 1 ? "Only whoever put the lights out can give up for everybody."
        : null;

    private void GiveUp()
    {
        var table = TableOf(ReactiveScope.ClientId);
        var people = People(table).Length;

        lock (table.Gate)
        {
            if (WhyNotGiveUp(table, ReactiveScope.UserId, people) is { } reason)
            {
                throw new UserException(reason);
            }

            table.Game!.Advance(Game.Feel.Seconds);
        }

        End(table);
    }

    /// <summary>A tap on a thing counts as pointing at it in the sample room, and for a page whose camera can't be looked through.</summary>
    private void Tap(string thing, Moment? shown)
    {
        var client = ReactiveScope.ClientId;
        var table = TableOf(client);

        if (!int.TryParse(thing, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return;
        }

        lock (table.Gate)
        {
            if (table.IsOwn && !_blind.ContainsKey(client))
            {
                return;
            }
        }

        Point(table, id, shown);
    }

    /// <summary>A page whose camera can't be opened taps the thing in the list instead.</summary>
    private void NoCamera()
    {
        var client = ReactiveScope.ClientId;
        _blind[client] = true;
        Show(TableOf(client));
    }

    private static Moment? MomentOf(Table table) => Moment.Of(table.Number, table.Game);

    /// <summary>Somebody points at a thing.</summary>
    /// <param name="moment">The place in the game that their page showed when they pressed.</param>
    /// <returns>False when the game has moved on since that moment.</returns>
    private bool Point(Table table, int thing, Moment? moment)
    {
        Outcome outcome;

        lock (table.Gate)
        {
            if (table.Game is not { Phase: Phase.Play } game)
            {
                return false;
            }

            if (moment == null || moment != MomentOf(table))
            {
                return false;
            }

            outcome = game.Scan(thing);
            table.Flash = (++table.Moments, outcome, thing);
        }

        After(table, outcome);
        return true;
    }

    private void Enter(string digits, Moment? shown)
    {
        var table = TableOf(ReactiveScope.ClientId);
        Outcome outcome;

        lock (table.Gate)
        {
            if (table.Game is not { Phase: Phase.Play } game || digits.Length != CodeLock.Digits || !digits.All(c => c is >= '1' and <= '9'))
            {
                return;
            }

            if (shown?.IsAtLockOf(MomentOf(table)) != true)
            {
                return;
            }

            outcome = game.Enter([.. digits.Select(c => c - '0')]);
            table.Flash = (++table.Moments, outcome, -1);
        }

        After(table, outcome);
    }

    /// <summary>The voice says what a scan or a code did, and the game ends when it has to.</summary>
    private void After(Table table, Outcome outcome)
    {
        bool isOver;

        lock (table.Gate)
        {
            isOver = table.Game is { Phase: not Phase.Play };
        }

        if (isOver)
        {
            End(table);
            return;
        }

        Cue? cue = outcome switch
        {
            Outcome.Right => Cue.Right,
            Outcome.Wrong => Cue.Wrong,
            Outcome.Opened => Cue.Opened,
            Outcome.Solved => Cue.Solved,
            _ => null,
        };

        if (cue is { } said)
        {
            Say(table, Intercom.Say(said, Random.Shared));
        }
        else
        {
            Show(table);
        }
    }

    /// <summary>A hint from the rules, for time. The voice says it to everybody.</summary>
    /// <param name="before">What the voice says first, when a model answered somebody who asked for help.</param>
    /// <param name="asked">The place in the game at which the hint was asked for. A hint for a lock that has opened since costs nothing and is not given.</param>
    private void GiveHint(Table table, string userId, string? before, Moment? asked)
    {
        string? hint;

        lock (table.Gate)
        {
            if (table.Game is not { Phase: Phase.Play } game || asked?.IsAtLockOf(MomentOf(table)) != true)
            {
                return;
            }

            hint = game.Hint();
        }

        if (hint == null)
        {
            Say(table, Intercom.Say(Cue.NoHint, Random.Shared));
            return;
        }

        // The hint names things of this room, so its sound is made for this game and not kept
        Say(table, $"{before ?? Intercom.Say(Cue.Hint, Random.Shared)} {hint}", payer: userId);
    }

    /// <summary>The game at a table is over: the voice says so, and an escape is written down for everybody who was in it and is still at the table.</summary>
    private void End(Table table)
    {
        Game game;
        IReadOnlyList<string> people;
        DateTimeOffset since;
        bool isOwn;
        int number;
        var atTable = People(table);

        lock (table.Gate)
        {
            // A wrong scan and the scan that wins, or a scan and the clock, can both come here for one game
            if (table.Game is not { Phase: not Phase.Play } over || table.Crew.End(atTable) is not { } stayed)
            {
                return;
            }

            (game, people, since, isOwn, number) = (over, stayed, table.BeganAt, table.IsOwn, table.Number);
        }

        var isWon = game.Phase == Phase.Won;
        Log.Instance.Info(FormattableString.Invariant($"A game in {Place} was {(isWon ? "won" : "lost")} with {game.Left:0} s left, {game.Mistakes} mistakes and {game.Hints} hints"));
        Say(table, Intercom.Say(isWon ? Cue.Won : Cue.Lost, Random.Shared));

        if (isWon)
        {
            KeepEscapeAsync(table, number, people, new Escape((int)Math.Round(game.Left), isOwn, people.Count, game.Mistakes), since).ObserveInBackground();
        }
    }

    /// <summary>Runs the clocks of all tables, and clears what nobody is at.</summary>
    private async Task RunClockAsync()
    {
        var clock = Stopwatch.StartNew();
        var last = clock.Elapsed;

        while (!app.StoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(250, app.StoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            var now = clock.Elapsed;
            var passed = (now - last).TotalSeconds;
            last = now;

            foreach (var table in _tables.Values)
            {
                try
                {
                    Tick(table, passed);
                }
                catch (Exception e)
                {
                    // The other tables go on, and this one is tried again in a quarter of a second
                    Log.Instance.Error($"The clock of a table in {Place} failed: {e.GetType().Name}");
                }
            }

            DropOldPhotos();
        }
    }

    private void Tick(Table table, double passed)
    {
        var (isLow, isLost, isCleared) = (false, false, false);

        lock (table.Gate)
        {
            if (table.Game is { Phase: Phase.Play } game)
            {
                isLow = game.Advance(passed);
                isLost = game.Phase == Phase.Lost;
            }

            // Whoever comes next finds nothing of the last people's room or game
            if (table.EmptySince is { } since && DateTimeOffset.UtcNow - since > Grace && Clients(table).Length == 0)
            {
                table.Clear();
                table.EmptySince = null;
                isCleared = true;
            }
        }

        if (isCleared)
        {
            return;
        }

        if (isLost)
        {
            End(table);
        }
        else if (isLow)
        {
            Say(table, Intercom.Say(Cue.Low, Random.Shared));
        }
    }

    /// <summary>Shows everybody at a table what it is like now. Each page gets its own clues and nobody else's.</summary>
    private void Show(Table table)
    {
        // Two changes at once would otherwise build their views in one order and send them in the other, and a page would be left with the older one
        lock (table.Showing)
        {
            ShowInTurn(table);
        }
    }

    private void ShowInTurn(Table table)
    {
        var clients = Clients(table);
        var people = People(table);
        var views = new List<(int Client, string View)>();
        bool isPlaying;

        lock (table.Gate)
        {
            isPlaying = table.Game is { Phase: Phase.Play };
            var game = table.Game;
            var hands = game?.Deal(people);
            var current = game?.Current;

            foreach (var client in clients)
            {
                var mine = hands != null && hands.TryGetValue(client.UserId, out var hand) ? hand : [];
                var stage = game == null ? table.Stage.ToString().ToLowerInvariant() : game.Phase.ToString().ToLowerInvariant();

                views.Add((client.SessionId, JsonSerializer.Serialize(new
                {
                    N = table.Number,
                    Stage = stage,
                    table.IsOwn,
                    IsLooker = table.Looker == client.UserId,
                    Things = table.Things.Select(t => new { t.Id, Kind = t.Kind.ToString().ToLowerInvariant(), t.Label }),
                    People = people.Length,
                    InRoom,
                    Left = Math.Round(game?.Left ?? Game.Feel.Seconds, 1),
                    Total = Game.Feel.Seconds,
                    At = game?.At ?? 0,
                    Locks = game?.Chain.Locks.Count ?? 0,
                    Opened = game?.Opened.Select(t => t.Id) ?? [],
                    Mistakes = game?.Mistakes ?? 0,
                    Hints = game?.Hints ?? 0,
                    Lock = current == null ? null : new
                    {
                        Kind = current.Kind.ToString().ToLowerInvariant(),
                        current.Title,
                        current.Task,
                        Clues = mine,
                        Elsewhere = current.Texts.Count + game!.Told.Count - mine.Count,
                        Wires = current is OrderLock order ? order.Order.Select(t => t.Id).Order().ToArray() : Array.Empty<int>(),
                        Wired = game.Wired.Select(t => t.Id),
                        Keypad = game.IsKeypadOpen,
                        game.HintsLeft,
                        NoHint = game.WhyNotHint,
                    },
                    Line = table.Line is { } line ? new { line.Id, line.Words } : null,
                    Flash = table.Flash is { } flash ? new { flash.Id, Outcome = flash.Outcome.ToString().ToLowerInvariant(), flash.Thing } : null,
                    CanLook = !_blind.ContainsKey(client.SessionId),
                    NoGiveUp = WhyNotGiveUp(table, client.UserId, people.Length),
                    table.IsEscapeLost,
                }, Json)));
            }
        }

        foreach (var (client, view) in views)
        {
            _view.SetFor(client, view);
            _isPlaying.SetFor(client, isPlaying);
        }
    }
}
