return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per show (?room=). Without a room, the page only offers to start one or to join by its code.
public record SessionIdentity(string? Room);

/// <param name="Topic">What the show is about, from the page that started it.</param>
/// <param name="Stage">Asks for the big screen, with the host on it. Only the person who started the show gets it.</param>
public record ClientParameters(string? Topic, string? Stage);

[App]
[PersonalData("limelight_person", "user_id")]
[PersonalData("limelight_used", "user_id")]
public partial class LimelightApp(IApp<SessionIdentity, ClientParameters> app)
{
    // No 0 or O and no 1 or I, so that a code is read right from across the room
    private const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 5;
    private const int LongestTopic = 400;

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#120C09",
        ["foreground"] = "#FBF0DA",
        ["card"] = "#261B15",
        ["muted"] = "#1B130F",
        ["muted-foreground"] = "#C2AE98",
        ["border"] = "#4A382C",
        ["primary"] = "#FFC35A",
        ["primary-foreground"] = "#1E130B",
        ["destructive"] = "#FF8A70",
        ["font-sans"] = "Archivo",
        ["font-body"] = "Archivo",
        ["font-heading"] = "Big Shoulders Display",
        ["text-primary"] = "#FBF0DA",
        ["text-secondary"] = "#FBF0DA",
        ["text-tertiary"] = "#C2AE98",
        ["text-quaternary"] = "#C2AE98",
    });

    private Audio Audio { get; } = new(app);

    private readonly VisemeAnalyzer _lips = new();
    private readonly Lock _gate = new();

    // The show has the right answers, everybody's answers and their user ids, so no browser may ask for it. Each page is drawn from it on the server
    [ServerOnly]
    private readonly Reactive<Show> _show = new(new Show());

    /// <summary>Who started the show in this room. Only their pages are big screens.</summary>
    [ServerOnly]
    private readonly Reactive<string?> _host = new(null);

    private readonly Reactive<bool> _writing = new(false);

    [ServerOnly]
    private readonly Reactive<string> _said = new("");

    [ServerOnly]
    private readonly Reactive<Sign> _sign = new(new Sign());

    private readonly Reactive<string?> _trouble = new(null);

    /// <summary>True when the host has used up today's shows. The page then offers no microphone, because listening costs money too.</summary>
    private readonly Reactive<bool> _hostSpent = new(false);

    private readonly ClientReactive<string> _nameDraft = new("");

    /// <summary>True when the person on this page has used up today's shows.</summary>
    private readonly ClientReactive<bool> _spent = new(false);
    private readonly ClientReactive<bool> _aboutOpen = new(false);
    private readonly ClientReactive<bool> _deleted = new(false);
    private readonly ClientReactive<string> _codeDraft = new("");
    private readonly ClientReactive<string> _answerDraft = new("");
    private readonly ClientReactive<bool> _joiningHere = new(false);
    private readonly ClientReactive<string?> _problem = new(null);

    // The show that runs now. Another one, or an end, cancels it
    private CancellationTokenSource _run = new();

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

            Log.Instance.Error($"A press failed in room {RoomTag}: {args.Exception.GetType().Name}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(new Store(app).CreateTablesAsync);

        if (InRoom)
        {
            // A room that was cut off for a moment may not have heard of a deletion, so it reads the marks of the deletions then
            SomebodyForgotten.Subscribe(somebody => ForgetHere(somebody.UserId), onMissed: () => ForgetMissedAsync().ObserveInBackground(e => Log.Instance.Warning($"Room {RoomTag} could not read who deleted their data meanwhile: {e.GetType().Name}")));
        }

        app.OnClientJoined(async (context, parameters) =>
        {
            if (InRoom && parameters is { Stage.Length: > 0, Topic: { Length: > 0 } topic })
            {
                Claim(context.UserId, topic);
            }

            await GreetAsync(context.ClientSessionId, context.UserId);
        });

        UI.Root([Page.Default], content: Render);
    }

    /// <summary>Phones answer at the same moment, so every change to the show goes through here.</summary>
    private Show Change(Func<Show, Show> change)
    {
        lock (_gate)
        {
            return _show.Value = change(_show.Value);
        }
    }

    /// <summary>A change by the show that is running. A show that somebody ended must not change the one after it.</summary>
    /// <exception cref="OperationCanceledException">This show has been ended.</exception>
    private Show Change(CancellationToken stop, Func<Show, Show> change)
    {
        lock (_gate)
        {
            stop.ThrowIfCancellationRequested();
            return Change(change);
        }
    }

    /// <summary>The room in the log. A code lets anybody into the room, and one of five characters can be found from its hash, so the log has a random mark that only tells two rooms apart.</summary>
    private string RoomTag { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));

    /// <summary>Makes the first person who brings a topic to an empty room its host. When they reload the page, the topic comes again and changes nothing.</summary>
    private void Claim(string userId, string topic)
    {
        lock (_gate)
        {
            if (_host.Value != null)
            {
                return;
            }

            _host.Value = userId;
        }

        Prepare(topic, userId);
    }

    /// <summary>Fills in the name the person played under last time, and finds out whether they have shows left today.</summary>
    private async Task GreetAsync(int clientId, string userId)
    {
        try
        {
            var began = Stopwatch.GetTimestamp();
            var name = await _keeper.ArriveAsync(userId);
            var isSpent = await _keeper.IsSpentAsync(userId, Costly.Show);

            if (!WasForgottenSince(userId, began))
            {
                _nameDraft.SetFor(clientId, name);
            }

            _spent.SetFor(clientId, isSpent);
        }
        catch (Exception e)
        {
            // The page works without them: the name field starts empty
            Log.Instance.Warning($"Could not read what is kept about a person who came to room {RoomTag}: {e.GetType().Name}");
        }
    }

    private static string NewCode() => RandomNumberGenerator.GetString(CodeLetters, CodeLength);

    private Task StartRoomAsync(string topic)
    {
        topic = Rules.Clean(topic, LongestTopic);
        return topic.Length == 0 ? Task.CompletedTask : ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewCode(), topic, stage = 1 }));
    }

    private Task EnterRoomAsync()
    {
        var code = Rules.Clean(_codeDraft.Value, 20).ToUpperInvariant();

        if (code.Length != CodeLength || code.Any(c => !CodeLetters.Contains(c)))
        {
            throw new UserException($"A code has {CodeLength} letters and numbers. It is on the big screen.");
        }

        return ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = code }));
    }

    private async Task JoinAsync()
    {
        var id = ReactiveScope.UserId;
        var typed = _nameDraft.Value;

        if (Rules.WhyNotJoin(_show.Value, typed) is { } reason)
        {
            throw new UserException(reason);
        }

        if (_show.Value.Find(id) != null)
        {
            return;
        }

        var (began, begun) = (Stopwatch.GetTimestamp(), _keeper.Now);
        var name = Rules.Clean(typed, Rules.LongestName);
        bool? isFit = true;
        string? spent = null;

        // A name that was kept has been checked before
        if (name != await _keeper.ArriveAsync(id))
        {
            spent = await _keeper.WhyNotAsync(id, Costly.Name);
            isFit = spent != null ? null : (await ScreenAsync([name], "names that people want to play under", app.StoppingToken))[0];
        }

        if (isFit == false)
        {
            throw new UserException("That name can't go on the wall. Choose another one.");
        }

        // "Delete my data" may have been pressed while the name was checked, here, on the first page or in another room
        if (WasForgottenSince(id, began) || await _keeper.WasForgottenSinceAsync(id, begun))
        {
            return;
        }

        // A name that nobody could check is not shown, and the person plays all the same
        var joined = Change(show => Rules.Join(show, id, isFit == true ? name : null)).Find(id);

        if (joined == null)
        {
            throw new UserException(Rules.WhyNotJoin(_show.Value, typed) ?? "That didn't work. Try again.");
        }

        _since.TryAdd(id, begun);
        _joiningHere.Value = false;
        _problem.Value = isFit == true ? null : Rules.SaidToUnnamed(spent, joined.Name);

        if (_show.Value.Phase == Phase.Lobby)
        {
            Light(new Sign(joined.Name, Sound.Join));
        }

        // The name is kept unless the data was deleted meanwhile, and then the person is not in the show either
        if ((isFit == true && !await _keeper.KeepNameAsync(id, name, begun)) || WasForgottenSince(id, began))
        {
            ForgetHere(id);
        }
    }

    private async Task AnswerAsync(string text)
    {
        var id = ReactiveScope.UserId;

        if (Rules.WhyNotAnswer(_show.Value, id, text) is { } reason)
        {
            throw new UserException(reason);
        }

        if (Rules.IsWritten(_show.Value.Question!.Kind) && await _keeper.WhyNotAsync(id, Costly.Answer) is { } spent)
        {
            throw new UserException(spent);
        }

        Change(show => Rules.Answer(show, id, text, DateTimeOffset.UtcNow));
        _answerDraft.Value = "";
        _problem.Value = null;
    }

    private void Pick(int claim)
    {
        var id = ReactiveScope.UserId;

        if (Rules.WhyNotPick(_show.Value, id, claim) is { } reason)
        {
            throw new UserException(reason);
        }

        Change(show => Rules.Pick(show, id, claim));
    }

    /// <summary>Puts a word on the wall or makes a sound there.</summary>
    private void Light(Sign sign) => _sign.Value = sign with { Beat = _sign.Value.Beat + 1 };
}
