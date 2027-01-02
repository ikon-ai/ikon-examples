return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per room of detectives (?room=). The page gives itself a room before it connects (frontend-node/src/lib/alibi/room.ts)
public record SessionIdentity(string? Room);

/// <param name="Case">The case that a shared link opens.</param>
/// <param name="Time">How many seconds it took the one who shared it.</param>
/// <param name="Questions">And how many questions.</param>
public record ClientParameters(string? Case = null, int? Time = null, int? Questions = null);

[App]
public partial class AlibiApp(IApp<SessionIdentity, ClientParameters> app)
{
    /// <summary>What the app keeps about one person, in every room: the cases they have played, and what they have used on one day (an <see cref="Allowance"/>).</summary>
    [Ikon.Teleport.Teleport]
    public sealed partial record Mine(List<string> Played, int Day, int Questions, int Cases);

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#F4B9B4",
        ["foreground"] = "#2D1736",
        ["card"] = "#FFFAF0",
        ["muted"] = "#F9D6CF",
        ["muted-foreground"] = "#6B3F63",
        ["border"] = "#D98F90",
        ["primary"] = "#14595B",
        ["primary-foreground"] = "#FFFAF0",
        ["destructive"] = "#B32A1A",
        ["radius"] = "rounded-lg",
        ["font-sans"] = "Jost",
        ["font-body"] = "Jost",
        ["font-heading"] = "Jost",
        ["text-primary"] = "#2D1736",
        ["text-secondary"] = "#2D1736",
        ["text-tertiary"] = "#6B3F63",
        ["text-quaternary"] = "#6B3F63",
    });

    private Audio Audio { get; } = new(app);

    private readonly Lock _gate = new();

    // Holds the truth, so no client may read it. The views draw a Screen, which leaves the truth out
    [ServerOnly]
    private readonly Reactive<Play?> _play = new(null);

    /// <summary>What each suspect is doing now, in the order of the case.</summary>
    private readonly Reactive<IReadOnlyList<Talk>> _talks = new([]);

    /// <summary>Two cards that somebody has just laid against each other, for as long as everybody looks at them.</summary>
    private readonly Reactive<Moment?> _moment = new(null);
    private readonly Reactive<string?> _hint = new(null);

    /// <summary>The address of the drawing of the room.</summary>
    private readonly Reactive<string> _picture = new("");
    private readonly Reactive<string> _language = new("en");
    private readonly Reactive<bool> _isWriting = new(false);

    /// <summary>The room is done with its case before the next one is written.</summary>
    private readonly Reactive<bool> _isWaiting = new(false);

    /// <summary>The detectives with a page open, by user, in the order they came. The first one is the host.</summary>
    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Detective>> _detectives = new([]);

    /// <summary>Pages that only show the room and the board to everybody.</summary>
    private readonly ReactiveHashSet<int> _bigScreens = new();

    // Kept from one room to the next, so it can't belong to the instance
    [ServerOnly]
    private readonly PersistentGlobalUserReactive<Mine?> _mine = new(null);

    private readonly ClientReactive<int> _chosen = new(0);
    private readonly ClientReactive<Card?> _lifted = new(null);
    private readonly ClientReactive<int?> _held = new(null);
    private readonly ClientReactive<bool> _isNaming = new(false);
    private readonly ClientReactive<bool> _isInviting = new(false);
    private readonly ClientReactive<bool> _isMore = new(false);
    private readonly ClientReactive<bool> _hasSound = new(true);
    private readonly ClientReactive<string> _draft = new("");

    /// <summary>The person's own question while it waits for its answer. Nobody else sees it before it has passed the check.</summary>
    private readonly ClientReactive<string> _asked = new("");
    private readonly ClientReactive<string?> _problem = new(null);

    // The case that is on. The next one cancels what still runs for it
    private CancellationTokenSource _run = new();

    private string? HostId => _detectives.Value.Count > 0 ? _detectives.Value[0].Id : null;

    private bool IsHost => ReactiveScope.UserId == HostId;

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

        app.OnStarting(PrepareSoundsAsync);
        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context, parameters));

        app.OnClientLeft(async context =>
        {
            _bigScreens.Remove(context.ClientSessionId);
            _heldBy.TryRemove(context.ClientSessionId, out _);

            if (app.Clients.All(c => c.UserId != context.UserId))
            {
                lock (_gate)
                {
                    _detectives.Value = [.. _detectives.Value.Where(d => d.Id != context.UserId)];
                }

                CountIfEveryoneHasVoted();
            }
        });

        ListenToPresses();
        UI.Root([Page.Default], content: Render);
    }

    private async Task ArriveAsync(Context context, ClientParameters parameters)
    {
        lock (_gate)
        {
            if (_detectives.Value.All(d => d.Id != context.UserId))
            {
                _detectives.Value = [.. _detectives.Value, Detective.Next(context.UserId, _detectives.Value)];
            }
        }

        await _mine.LoadForAsync(context.UserId);

        // People who come at the same moment open one case, not one each
        await _opening.WaitAsync();

        try
        {
            if (_play.Value == null)
            {
                _language.Value = Languages.OfLocale(context.Locale).Code;
                await OpenAsync(parameters.Case is { } id && await ReadCaseAsync(id) is { } shared ? shared : await FindCaseAsync(_language.Value) ?? await ReadReadyAsync(ReadyCases[0], _language.Value));
            }
        }
        finally
        {
            _opening.Release();
        }
    }

    /// <summary>People press at the same moment, so every change to the play goes through here.</summary>
    private Play Change(Func<Play, Play> change)
    {
        lock (_gate)
        {
            return (_play.Value = change(_play.Value ?? throw new UserException("The case isn't open yet.")))!;
        }
    }

    /// <summary>A change for the case that is on. Work that was started for the case before must not change this one.</summary>
    /// <exception cref="OperationCanceledException">Another case has been opened.</exception>
    private Play Change(CancellationToken stop, Func<Play, Play> change)
    {
        lock (_gate)
        {
            stop.ThrowIfCancellationRequested();
            return Change(change);
        }
    }

    private Mine MineOf(string user) => _mine.ValueFor(user) ?? new Mine([], 0, 0, 0);

    private static Allowance AllowanceOf(Mine mine) => new Allowance(DateOnly.FromDayNumber(mine.Day), mine.Questions, mine.Cases).On(DateOnly.FromDateTime(DateTime.UtcNow));

    /// <summary>Counts something that costs money.</summary>
    /// <exception cref="UserException">The person has had enough of it today.</exception>
    private void Use(string user, Func<Allowance, string?> whyNot, Func<Allowance, Allowance> use)
    {
        lock (_gate)
        {
            var mine = MineOf(user);
            var left = AllowanceOf(mine);

            if (whyNot(left) is { } reason)
            {
                throw new UserException(reason);
            }

            left = use(left);
            _mine.SetFor(user, mine with { Day = left.Day.DayNumber, Questions = left.Questions, Cases = left.Cases });
        }
    }

    private void SetTalk(int who, Func<Talk, Talk> change)
    {
        lock (_gate)
        {
            _talks.Value = [.. _talks.Value.Select((t, i) => i == who ? change(t) : t)];
        }
    }

    /// <summary>The people who can vote now: connected, and not only a big screen.</summary>
    private HashSet<string> Voters()
    {
        var connected = app.Clients.ConnectedIds.ToHashSet();
        return [.. app.Clients.Where(c => connected.Contains(c.SessionId) && !_bigScreens.Contains(c.SessionId) && _detectives.Value.Any(d => d.Id == c.UserId)).Select(c => c.UserId)];
    }

    private void Vote(int suspect)
    {
        if (_play.Value is not { } play)
        {
            return;
        }

        if (Rules.WhyNotName(play) is { } reason)
        {
            throw new UserException(reason);
        }

        var who = ReactiveScope.UserId;
        var isFirst = play.Phase != Phase.Voting;
        var stop = _run.Token;
        var ends = Change(p => Rules.Vote(p, who, suspect, DateTimeOffset.UtcNow)).VoteEnds;

        if (!CountIfEveryoneHasVoted() && isFirst)
        {
            CountLaterAsync(ends, stop).ObserveInBackground();
        }
    }

    private async Task CountLaterAsync(DateTimeOffset? ends, CancellationToken stop)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Rules.VoteSeconds), stop);
            Count(ends);
        }
        catch (OperationCanceledException)
        {
            // Another case has been opened
        }
    }

    private bool CountIfEveryoneHasVoted()
    {
        if (_play.Value is not { Phase: Phase.Voting } play || !Rules.HasEveryoneVoted(play, Voters()))
        {
            return false;
        }

        Count(play.VoteEnds);
        return true;
    }

    /// <param name="ends">When the vote that is to be counted ends. Another vote may have been opened since.</param>
    private void Count(DateTimeOffset? ends)
    {
        Play before, after;

        lock (_gate)
        {
            if (_play.Value is not { } play || !Rules.IsVote(play, ends))
            {
                return;
            }

            before = play;
            after = Change(p => Rules.Count(p, DateTimeOffset.UtcNow));
        }

        _hint.Value = null;

        if (after.Phase == Phase.Solved)
        {
            Close(after);
            return;
        }

        if (after.Cleared.Except(before.Cleared).FirstOrDefault(-1) is >= 0 and var wrong)
        {
            // Somebody who is blamed for nothing says so aloud
            SetTalk(wrong, t => t with { Mood = Mood.Offended, Words = after.Case.Suspects[wrong].Offended, By = "", Question = "" });
            PlaySound("miss");
            SayAloudAsync(wrong, after.Case.Suspects[wrong].Offended, _run.Token).ObserveInBackground();
        }
    }

    private void GiveUp()
    {
        // The ending is read aloud, which is worth a case that nobody has paid for with a question
        if (_play.Value is { Began: null, IsOver: false })
        {
            Use(ReactiveScope.UserId, a => a.WhyNotAsk(), a => a.Ask(opens: true));
        }

        Close(Change(p => Rules.GiveUp(p, DateTimeOffset.UtcNow)));
    }

    /// <summary>Shows who it was.</summary>
    private void Close(Play play)
    {
        // Somebody can give up before the first question, and has still been told who it was
        RememberPlayed(play);

        // An answer that is still on its way would talk over the ending. A confession has no detective, and is heard to its end
        foreach (var who in _answers.Keys.Where(who => _talks.Value[who] is { IsBusy: true, By.Length: > 0 }))
        {
            Hush(who);
        }

        var culprit = play.Case.Plot.Culprit;
        _talks.Value = [.. _talks.Value.Select((t, i) => new Talk(Mood: i == culprit ? Mood.Shocked : play.Phase == Phase.Solved ? Mood.Amused : Mood.Calm, Torn: i == culprit ? t.Torn + 1 : t.Torn))];
        PlaySound("win");
        NarrateAsync(play.Case.Ending, _run.Token).ObserveInBackground();
        Log.Instance.Info($"Case {play.Case.Id} in room {app.SessionIdentity.Room} ended: {play.Phase}, {play.Questions} questions, {play.Caught.Count} lies caught, {play.Cleared.Count} wrong names");
    }

    private void AskForHint()
    {
        var hint = Rules.HintFor(Change(p => p.IsOver ? p : p with { Questions = p.Questions + Rules.PriceOfHint }));
        var c = _play.Value!.Case;
        _hint.Value = hint.Kind switch
        {
            HintKind.Ask => $"Ask {c.Suspects[hint.Suspect].Name} about {c.Times[hint.Index]}.",
            HintKind.Look => $"Look at this: {c.Things[hint.Index].Name}.",
            HintKind.Lay => $"Two cards about {c.Times[hint.Index]} don't fit together.",
            _ => "You know enough to name the culprit.",
        };
    }

    private void PickUp(int thing)
    {
        _held.Value = thing;

        if (_play.Value is { IsOver: false } play && !play.Board.Contains(Card.OfThing(thing)))
        {
            Change(p => Rules.TurnUp(p, [Card.OfThing(thing)]));
            _hint.Value = null;
            PlaySound("card", ReactiveScope.ClientId);
        }
    }
}
