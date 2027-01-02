using Ikon.App.Pointer.Protocol;

/// <summary>The help itself: a question or a change comes in, a picture is asked for and looked at, and the pointer moves.</summary>
public partial class PointerApp
{
    private const int LongestQuestion = 300;

    // A longer question is replaced on the page by the short title that the model writes
    private const int LongestTitle = 70;
    private const int LargestPicture = 4_000_000;
    private const int MostLooksInTenMinutes = 120;

    private readonly Queue<long> _looks = new();
    private Help? _help;
    private PointerShow? _shown;
    private int _run;
    private CancellationTokenSource? _looking;
    private bool _isPaused;

    // The first page's question, until something else is asked
    private PracticeStep? _practice;
    private readonly List<string> _practised = [];

    private void ListenToStage()
    {
        app.OnMessage<PointerLook>((look, client) =>
        {
            if (client == _owner && look.Picture.Length is > 0 and <= LargestPicture && Enum.TryParse<Why>(look.Why, ignoreCase: true, out var why) && Enum.IsDefined(why))
            {
                Task.Run(() => LookAsync(look, why)).ObserveInBackground();
            }

            return Task.CompletedTask;
        });
        app.OnMessage<PointerPractice>(async (look, client) =>
        {
            if (client == _owner)
            {
                await PractiseAsync(new PracticeLook(look.Tool, look.Tilt, look.IsKept, look.IsAsking, look.IsGone));
            }
        });
        app.OnMessage<PointerGuide>((approved, client) =>
        {
            if (client == _owner && app.Clients[client]?.UserId is { } userId)
            {
                Task.Run(() => SaveGuideAsync(approved, client, userId)).ObserveInBackground();
            }

            return Task.CompletedTask;
        });
        app.OnMessage<PointerAct>((act, client) =>
        {
            if (act.What == "ready")
            {
                return WelcomeAsync(client);
            }

            if (client != _owner)
            {
                return Task.CompletedTask;
            }

            if (act.What is not ("talk" or "talked"))
            {
                return ActAsync(act.What, client);
            }

            // The microphone answers through this same loop, so the loop can't wait for it
            Task.Run(() => TalkAsync(act.What == "talk", client)).ObserveInBackground();
            return Task.CompletedTask;
        });
    }

    private void StartOver()
    {
        _looking?.Cancel();
        (_help, _practice, _isPaused) = (null, null, false);
        _practised.Clear();
        _run++;
    }

    /// <summary>What the person types or says. While a help is going on, the words belong to that help.</summary>
    private async Task AskAsync(string words, int client)
    {
        words = words.ReplaceLineEndings(" ").Trim();

        if (client != _owner || words.Length == 0)
        {
            return;
        }

        words = words.Length <= LongestQuestion ? words : words[..LongestQuestion];
        _problem.SetFor(client, null);
        Why why;
        bool isPaused;

        lock (_gate)
        {
            isPaused = _isPaused;

            if (_help is { IsOver: false } help)
            {
                help.Say(words);
                why = Why.Say;
            }
            else
            {
                (_help, _practice, why) = (new Help(words), null, Why.Ask);
                SetTitle(words);
            }
        }

        // The question waits until the person goes on
        if (!isPaused)
        {
            await WantAsync(why);
        }
    }

    /// <summary>Asks the browser for one picture. It sends none while the person has paused.</summary>
    private async Task WantAsync(Why why)
    {
        int run;

        lock (_gate)
        {
            _looking?.Cancel();
            run = ++_run;
        }

        await TellAsync(new Move(Phase.Looking, ""), run, 0);
        await app.SendMessageAsync(new PointerWant { Run = run, Why = $"{why}".ToLowerInvariant() }, _owner);
    }

    private async Task LookAsync(PointerLook look, Why why)
    {
        CancellationTokenSource stop;
        string situation;

        if (_help is { } waiting && !waiting.MayLook(why))
        {
            await app.SendMessageAsync(new PointerShow { Run = look.Run, Phase = "enough" }, _owner);
            return;
        }

        await ReadUseAsync(_ownerUser!);

        lock (_gate)
        {
            if (_help is not { } asked || look.Run != _run || _isPaused)
            {
                return;
            }

            if (!MayLookAgain())
            {
                TellAsync(new Move(Phase.Trouble, "I've looked at your screen very often in the last ten minutes. Wait a few minutes, then try again."), _run, asked.Number).ObserveInBackground();
                return;
            }

            if (!Has(_ownerUser!, Costly.Look))
            {
                TellAsync(new Move(Phase.Trouble, "I can't look at your screen any more today. Try again tomorrow."), _run, asked.Number).ObserveInBackground();
                return;
            }

            Use(_ownerUser!, Costly.Look);
            _looking?.Cancel();
            stop = _looking = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            situation = asked.Situation(why);
        }

        try
        {
            var sight = await Looker.LookAsync(new Picture(look.Picture), situation, stop.Token);
            Move? move;
            int number;

            lock (_gate)
            {
                if (_help is not { } help || look.Run != _run || _isPaused || stop.IsCancellationRequested)
                {
                    return;
                }

                move = help.Take(sight.ToFinding(), why);
                number = help.Number;
                _language = sight.First.Language is { Length: > 0 } language ? language : _language;

                if ((why == Why.Say || _title.ValueFor(_owner).Length > LongestTitle) && sight.First.Title.Trim() is { Length: > 0 and <= 90 } title)
                {
                    SetTitle(title);
                }
            }

            Log.Instance.Info($"Looked at a {look.Source} for {why} in room {app.SessionIdentity.Room}: {move?.Phase.ToString() ?? "nothing new"} in {sight.Seconds:0.0} s, the first look {sight.FirstSeconds:0.0} s");

            // Without a move the browser still hears that the look is over
            await (move == null ? app.SendMessageAsync(new PointerShow { Run = look.Run, Phase = "same" }, _owner).AsTask() : TellAsync(move, look.Run, number));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Something newer was asked, or the person has paused
        }
        catch (AIPlatformDenialException e)
        {
            // Out of credits or not allowed: another try right away gets the same answer
            Log.Instance.Warning($"No AI for a look at a {look.Source} in room {app.SessionIdentity.Room}: {e.Message}");
            await TellAsync(new Move(Phase.Trouble, "The AI is paused right now. Try again later."), look.Run, 0);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A look at a {look.Source} in room {app.SessionIdentity.Room} failed, the person can try again: {e.GetType().Name}");
            await TellAsync(new Move(Phase.Trouble, "I couldn't look at your screen. Try again."), look.Run, 0);
        }
    }

    private bool MayLookAgain()
    {
        var now = Environment.TickCount64;

        while (_looks.TryPeek(out var first) && now - first > TimeSpan.FromMinutes(10).TotalMilliseconds)
        {
            _looks.Dequeue();
        }

        if (_looks.Count >= MostLooksInTenMinutes)
        {
            return false;
        }

        _looks.Enqueue(now);
        return true;
    }

    /// <summary>What the person presses beside the screen.</summary>
    private async Task ActAsync(string what, int client)
    {
        switch (what)
        {
            case "next" when _help != null:
                await WantAsync(Why.Next);
                break;
            case "again" when _help != null:
                await WantAsync(Why.Again);
                break;
            case "lost" when _help != null:
                await WantAsync(Why.Lost);
                break;
            case "show":
                await MoveAsync(help => help.ShowRisky());
                break;
            case "pause":
                lock (_gate)
                {
                    _isPaused = true;
                    _looking?.Cancel();
                    _run++;
                }

                Hush();
                StopTalkingAsync(client).ObserveInBackground();
                await TellAsync(new Move(Phase.Paused, ""), _run, 0);
                break;
            case "resume":
                _isPaused = false;

                if (_help is { IsOver: false })
                {
                    await WantAsync(Why.Say);
                }
                else
                {
                    await TellAsync(new Move(Phase.Idle, ""), _run, 0);
                }

                break;

            // Another screen, or the end of this one: nothing of the last help is kept
            case "clear":
                lock (_gate)
                {
                    StartOver();
                }

                Hush();
                StopTalkingAsync(client).ObserveInBackground();
                SetTitle("");
                SetOwner(_steps, 0);
                await TellAsync(new Move(Phase.Idle, ""), _run, 0);
                break;
            case "stop":
                await MoveAsync(help => help.Stop());
                break;
        }
    }

    private async Task TalkAsync(bool isStarting, int client)
    {
        try
        {
            await (isStarting ? StartTalkingAsync(client) : StopTalkingAsync(client));
        }
        catch (UserException refused)
        {
            _problem.SetFor(client, refused.Message);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"The microphone of the small window did not {(isStarting ? "start" : "stop")} in room {app.SessionIdentity.Room}: {e.Message}");
            _problem.SetFor(client, "The microphone didn't work. Allow it for this page, or type.");
        }
    }

    private async Task MoveAsync(Func<Help, Move?> how)
    {
        Move? move;
        int number;

        lock (_gate)
        {
            move = _help == null ? null : how(_help);
            number = _help?.Number ?? 0;
        }

        if (move != null)
        {
            await TellAsync(move, _run, number);
        }
    }

    private async Task PractiseAsync(PracticeLook look)
    {
        PracticeStep? step = null;
        var isFurther = false;
        int number;

        lock (_gate)
        {
            if (_help == null && Practice.Next(look) is var next && next != _practice)
            {
                isFurther = _practice is { } last && next.Rank > last.Rank;

                if (isFurther && _practice!.Target.Length > 0)
                {
                    _practised.Add(_practice.Say);
                }
                else if (next.Rank < (_practice?.Rank ?? 0))
                {
                    // They have gone back, so those steps are to be done again
                    _practised.RemoveRange(Math.Min(next.Rank, _practised.Count), _practised.Count - Math.Min(next.Rank, _practised.Count));
                }

                (step, _practice) = (next, next);
            }

            number = _practised.Count + 1;
        }

        if (step == null)
        {
            return;
        }

        _language = "en-US";
        SetTitle(Practice.Question);
        await TellAsync(new Move(step.Target.Length == 0 ? Phase.Finished : Phase.Pointing, step.Say, isFurther ? Practice.Praise : ""), _run, number, step.Target);
    }

    /// <summary>Tells the pages where the pointer goes, and says it aloud.</summary>
    private async Task TellAsync(Move move, int run, int number, string target = "")
    {
        // Something newer was asked, or the person has paused, since this was found
        if (run < _run)
        {
            return;
        }

        SetOwner(_said, $"{move.Praise} {move.Say}".Trim());
        SetOwner(_steps, StepsDone().Count);
        await ShowAsync(new PointerShow
        {
            Run = run,
            Number = number,
            Phase = $"{move.Phase}".ToLowerInvariant(),
            Praise = move.Praise,
            Say = move.Say,
            Target = target,
            Left = (float)(move.Place?.Left ?? 0),
            Top = (float)(move.Place?.Top ?? 0),
            Right = (float)(move.Place?.Right ?? 0),
            Bottom = (float)(move.Place?.Bottom ?? 0),
            IsRisky = move.IsRisky,
        });
        Interlocked.Increment(ref _spoken);
        Speak($"{move.Praise} {move.Say}".Trim(), _owner == 0 ? [] : [_owner]);
    }

    private async Task ShowAsync(PointerShow show)
    {
        _shown = show;

        if (_owner is var owner and not 0)
        {
            await app.SendMessageAsync(show, owner);
        }

        TellFriends();
    }

    /// <summary>The sentences of the steps that were done, in order.</summary>
    private List<string> StepsDone()
    {
        lock (_gate)
        {
            return _help == null ? [.. _practised] : [.. _help.Done.Select(s => s.Say)];
        }
    }
}
