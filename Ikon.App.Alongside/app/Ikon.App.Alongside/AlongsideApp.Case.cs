/// <summary>A line of the conversation: what was said, or what was done.</summary>
public sealed record Line(LineKind Kind, string Text);

public enum LineKind
{
    Person,
    Agent,
    Done,
}

/// <summary>What the agent has asked for and the person has not answered yet.</summary>
public enum Ask
{
    Nothing,
    Ring,
    Look,
    Pump,
}

/// <summary>Where the agent's hand is. The number changes with every move, so that pointing twice at one part shows twice.</summary>
public sealed record Hand(Part Part, bool IsPressing, int Beat);

/// <summary>What is seen and heard on the machine.</summary>
public sealed record Happening(string Effect, Part Part, int Beat);

/// <summary>One case: the machine, what the agent may do with it, and the chat. A call goes on from what was written.</summary>
public partial class AlongsideApp
{
    private static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(3.5);
    private static readonly TimeSpan HandMoves = TimeSpan.FromSeconds(1);

    // Several presses in a row are told to the agent together
    private static readonly TimeSpan PressesTogether = TimeSpan.FromSeconds(1.2);

    private readonly Reactive<Machine> _machine = new(Machine.With(Trouble.Stone));
    private readonly Reactive<Happening> _happening = new(new Happening("", Part.Power, 0));
    private readonly Reactive<Hand?> _hand = new(null);
    private readonly Reactive<Sharing> _sharing = new(Sharing.Nothing);
    private readonly Reactive<Ask> _ask = new(Ask.Nothing);
    private readonly Reactive<IReadOnlyList<Line>> _lines = new([]);
    private readonly Reactive<bool> _isWriting = new(false);
    private readonly Reactive<bool> _isPumpSent = new(false);
    private readonly Reactive<bool> _isClosed = new(false);

    private readonly Lock _caseLock = new();
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly List<string> _unseen = [];
    private string _language = "English";
    private int _beat;
    private int _asked;

    // How much the person had said when they refused a card
    private readonly ConcurrentDictionary<Ask, int> _refused = new();
    private readonly List<string> _news = [];
    private int _isWarm;

    // A new case makes everything that still runs for the old one stop
    private CancellationTokenSource _case = new();

    /// <summary>Starts again with a machine that has the fault.</summary>
    private void Begin(Trouble trouble)
    {
        _talk?.Call.End();
        _case.Cancel();
        _case = new CancellationTokenSource();

        lock (_caseLock)
        {
            _unseen.Clear();
        }

        _machine.Value = Machine.With(trouble);
        _hand.Value = null;
        _sharing.Value = Sharing.Nothing;
        _ask.Value = Ask.Nothing;
        _lines.Value = [];

        lock (_news)
        {
            _news.Clear();
        }

        _refused.Clear();
        _isPumpSent.Value = false;
        _isClosed.Value = false;
    }

    /// <summary>Something the person wrote. In a call it goes into the call.</summary>
    private void Say(string text)
    {
        text = Typed.Cut(text);

        if (text.Length == 0)
        {
            return;
        }

        if (_talk is { } talk)
        {
            talk.Line.Type(text);
            return;
        }

        Add(new Line(LineKind.Person, text));
        Answer(null);
    }

    private void Add(Line line)
    {
        lock (_caseLock)
        {
            if (_talk is { } talk)
            {
                talk.Done.Add((DateTime.UtcNow, line));
            }
            else
            {
                _lines.Value = [.. _lines.Value, line];
            }
        }
    }

    /// <summary>A press of the person. The agent hears about it when they look at the machine together.</summary>
    private void PressByPerson(Part part)
    {
        var what = Do(part);

        // The first answer is seconds faster when a model was called before it. Somebody who presses will write soon
        Task.Run(WarmAsync).ObserveInBackground();

        if (_hand.Value is { IsPressing: false } hand && hand.Part == part)
        {
            _hand.Value = null;
        }

        Notice($"The customer pressed the {Machine.NameOf(part)}. {what}");
    }

    private string Do(Part part)
    {
        Pressed pressed;

        lock (_caseLock)
        {
            pressed = _machine.Value.Press(part);
            _machine.Value = pressed.Machine;
            _happening.Value = new Happening(pressed.Effect, part, ++_beat);
        }

        if (pressed.Machine.IsHeating)
        {
            var current = _case.Token;
            Task.Run(async () =>
            {
                await Task.Delay(WarmUp, current);

                lock (_caseLock)
                {
                    if (!_machine.Value.IsHeating)
                    {
                        return;
                    }

                    _machine.Value = _machine.Value.Warm();
                }

                Notice(_machine.Value.Display == "READY" ? "The machine is warm and ready. Ask the customer to press the coffee button." : "The machine is warm.");
            }, current).ObserveInBackground();
        }

        return pressed.What;
    }

    /// <summary>Tells the agent what happened on the machine, when the person has let them look.</summary>
    private void Notice(string what)
    {
        if (_sharing.Value == Sharing.Nothing || _isClosed.Value)
        {
            return;
        }

        lock (_caseLock)
        {
            _unseen.Add(what);

            if (_unseen.Count > 1)
            {
                return;
            }
        }

        var current = _case.Token;
        Task.Run(async () =>
        {
            await Task.Delay(PressesTogether, current);
            string news;

            lock (_caseLock)
            {
                news = $"{string.Join(" ", _unseen)} The display shows {(_machine.Value.Display is { Length: > 0 } code ? code : "nothing")}.";
                _unseen.Clear();
            }

            Tell(news);
        }, current).ObserveInBackground();
    }

    private void Tell(string news)
    {
        if (_talk is { } talk)
        {
            talk.Conversation.Tell(news);
        }
        else
        {
            Answer(news);
        }
    }

    /// <summary>The person lets the agent look, or look and press.</summary>
    private void Share(Sharing sharing)
    {
        _ask.Value = Ask.Nothing;
        _sharing.Value = sharing;
        _hand.Value = new Hand(Part.Cup, false, ++_beat);
        Add(new Line(LineKind.Done, sharing == Sharing.Press ? $"{Support.Name} can see the machine and press its buttons" : $"{Support.Name} can see the machine"));
        Tell($"The customer lets you look at the machine{(sharing == Sharing.Press ? " and press its buttons" : ", and does the pressing themselves")}. {_machine.Value.Look()}");
    }

    private void StopSharing()
    {
        _sharing.Value = Sharing.Nothing;
        _hand.Value = null;
        Add(new Line(LineKind.Done, $"{Support.Name} no longer sees the machine"));
    }

    private void Refuse()
    {
        var asked = _ask.Value;

        // A second press comes after the question is gone
        if (asked == Ask.Nothing)
        {
            return;
        }

        _ask.Value = Ask.Nothing;
        _refused[asked] = SaidByPerson();
        Tell(asked switch
        {
            Ask.Ring => "The customer did not take the call. They would rather write. Carry on in the chat.",
            Ask.Look => "The customer does not want you to look at the machine. Go on with words.",
            _ => "The customer does not want the pump now.",
        });
    }

    /// <summary>Only the person can order the pump, with a button of their own.</summary>
    private void SendPump()
    {
        if (_ask.Value != Ask.Pump)
        {
            throw new UserException("There is nothing to send.");
        }

        _ask.Value = Ask.Nothing;
        _isPumpSent.Value = true;
        Add(new Line(LineKind.Done, "A new pump is on its way"));
        Tell("The customer said yes. The new pump is on its way and comes in two days.");
    }

    /// <summary>Answers in the chat: what the person wrote, or something that happened.</summary>
    private void Answer(string? news)
    {
        var current = _case.Token;

        if (news != null)
        {
            lock (_news)
            {
                _news.Add(news);
            }
        }

        var asked = Interlocked.Increment(ref _asked);
        Task.Run(() => AnswerAsync(asked, current), current).ObserveInBackground();
    }

    public sealed class Reply
    {
        [Description("What you write to the customer, in one or two short sentences and in their language")]
        public string Say { get; set; } = "";
    }

    /// <summary>
    /// If something happens while an answer is being written, that answer is not shown. Only the newest answer is shown, and it covers
    /// everything that happened before it.
    /// </summary>
    private async Task AnswerAsync(int asked, CancellationToken current)
    {
        await _writing.WaitAsync(current);

        try
        {
            if (asked != Volatile.Read(ref _asked))
            {
                return;
            }

            if (await UseAsync(used => used.WhyNotAnswer, used => used.WithAnswer()) is { } reason)
            {
                if (_lines.Value.LastOrDefault() is not { Kind: LineKind.Done } last || last.Text != reason)
                {
                    Add(new Line(LineKind.Done, reason));
                }

                return;
            }

            var lines = _lines.Value;
            List<string> news;

            lock (_news)
            {
                news = [.. _news];
            }

            _isWriting.Value = true;

            // Built once, because the pass is set up again after every tool, and a tool changes what Facts() returns
            var command = $"{Facts()}\n\nThe conversation:\n{Written(lines)}\n\n{(news.Count == 0 ? "Answer the customer." : $"What just happened: {string.Join(" ", news)}\nWrite to the customer about it.")}";
            var reply = await Emerge.Run<Reply>(LLMModel.Claude45Haiku, pass =>
            {
                pass.SystemPrompt = Support.Persona(isCall: false, null);
                pass.Command = command;
                pass.MaxWallTime = TimeSpan.FromSeconds(40);

                foreach (var tool in Tools(change => Task.FromResult(change()), isCall: false))
                {
                    pass.AddTool(tool);
                }
            }, current).AsTask().WaitAsync(current);

            // The news this answer covered is kept for the newer answer
            if (asked != Volatile.Read(ref _asked))
            {
                return;
            }

            lock (_news)
            {
                _news.Clear();
            }

            if (_talk == null && reply.Say.Trim() is { Length: > 0 } said && _lines.Value.LastOrDefault(l => l.Kind == LineKind.Agent)?.Text != said)
            {
                Add(new Line(LineKind.Agent, said));
            }
        }
        catch (OperationCanceledException) when (current.IsCancellationRequested)
        {
            // The person began another case
        }
        catch (Exception e)
        {
            Log.Instance.Error($"An answer in the chat failed for user {UserId}: {e.GetType().Name}");
            Add(new Line(LineKind.Done, $"{Support.Name} could not answer. Write again"));
        }
        finally
        {
            _isWriting.Value = false;
            _writing.Release();
        }
    }

    /// <summary>The first call to a model opens a connection, which takes seconds. It is a paid call like any other, so it is counted.</summary>
    private async Task WarmAsync()
    {
        if (Interlocked.Exchange(ref _isWarm, 1) == 1 || await UseAsync(used => used.WhyNotAnswer, used => used.WithAnswer()) != null)
        {
            return;
        }

        try
        {
            await Emerge.Run<Reply>(LLMModel.Claude45Haiku, pass => pass.Command = "Say: ready").AsTask();
        }
        catch (Exception e)
        {
            // Only the first answer comes slower
            Log.Instance.Debug($"Warming up the chat failed for user {UserId}: {e.GetType().Name}");
        }
    }

    private static string Written(IEnumerable<Line> lines) => string.Join("\n", lines.TakeLast(40).Select(l => l.Kind switch
    {
        LineKind.Person => $"Customer: {l.Text}",
        LineKind.Agent => $"You: {l.Text}",
        _ => $"[{l.Text}]",
    }));

    /// <summary>What is true right now. The agent knows of the machine only what they may see.</summary>
    private string Facts() => $"""
        {(_sharing.Value == Sharing.Nothing ? "You cannot see the machine. You know only what the customer tells you." : $"You see the machine. {_machine.Value.Look()} {(_sharing.Value == Sharing.Press ? "You may press." : "You may only point. The customer presses.")}")}
        {(Done() is { Length: > 0 } done ? $"Done so far, in this order: {done}." : "")}
        {(_ask.Value switch { Ask.Ring => "You are ringing the customer.", Ask.Look => "You have asked to look at the machine, and wait for the answer.", Ask.Pump => "You have asked if you may send the pump, and wait for the answer.", _ => "" })}
        {(_isPumpSent.Value ? "A new pump is on its way to the customer." : "")}
        {(_isClosed.Value ? "The case is closed." : "")}
        {(Past.Count == 0 ? "The customer has not been in touch before today." : $"Earlier cases of this customer: {string.Join("; ", Past.TakeLast(5).Select(p => $"{p.Day:yyyy-MM-dd}: {p.Wrong}, {p.Helped}"))}. Those are over, and nothing from them is still on its way. Mention them only when it helps.")}
        """;

    private string Done()
    {
        lock (_caseLock)
        {
            IEnumerable<Line> lines = _talk is { } talk ? [.. talk.Before, .. talk.Done.Select(d => d.Line)] : _lines.Value;
            return string.Join("; ", lines.Where(l => l.Kind == LineKind.Done).Select(l => l.Text));
        }
    }

    private int SaidByPerson() => _lines.Value.Count(l => l.Kind == LineKind.Person);

    /// <summary>After the person says no, the agent may not ask again until they have said something more.</summary>
    private void MayAsk(Ask ask)
    {
        if (_refused.TryGetValue(ask, out var said) && SaidByPerson() <= said)
        {
            throw new UserException("The customer just said no to that. Don't ask again. Help them with words.");
        }
    }

    /// <summary>What the agent can do. The same in the chat and on a call, except for ringing.</summary>
    private List<Tool> Tools(Func<Func<string>, Task<string>> change, bool isCall)
    {
        string[] parts = [.. Enum.GetValues<Part>().Select(p => p.ToString().ToLowerInvariant())];

        // Read when the answer or the turn begins, and not when the case is closed: a deletion may come in between
        var began = _deletions.Count;
        static Part PartOf(string name) => Enum.TryParse<Part>(name, ignoreCase: true, out var part) ? part : throw new UserException($"The machine has no part called {name}.");

        List<Tool> tools =
        [
            Tool.Of("AskToLook", "Asks the customer if you may look at the machine together with them. A card on their page lets them choose whether you may only look and point, or press too", () => change(() =>
            {
                if (_sharing.Value != Sharing.Nothing)
                {
                    return "You see the machine already.";
                }

                MayAsk(Ask.Look);
                _ask.Value = Ask.Look;
                return "The card is on the customer's page. Wait for their answer.";
            })),

            Tool.Of("PointAt", "Moves your hand on the customer's page to a part of the machine", (string part) => change(() =>
            {
                MustSee();
                _hand.Value = new Hand(PartOf(part), false, ++_beat);
                return "Your hand points at it.";
            })).WithAllowedValues("part", parts),

            Tool.Of("Press", "Does one step of the repair with your own hand, when the customer lets you", async (string step) =>
            {
                var wanted = Machine.Steps.FirstOrDefault(s => s.Name == step) ?? throw new UserException($"There is no step called {step}.");
                var isDone = await change(() =>
                {
                    MustSee();

                    if (_sharing.Value != Sharing.Press)
                    {
                        throw new UserException("The customer lets you point, not press. Point at the part and ask them to press it.");
                    }

                    if (wanted.IsDone(_machine.Value))
                    {
                        return $"That is so already. {_machine.Value.Look()}";
                    }

                    _hand.Value = new Hand(wanted.Part, true, ++_beat);
                    return "";
                });

                if (isDone.Length > 0)
                {
                    return isDone;
                }

                // The hand is on its way, and the part shouldn't move before it is there
                await Task.Delay(HandMoves, _case.Token);

                // The customer may have done it meanwhile
                if (!wanted.IsDone(_machine.Value))
                {
                    var what = Do(wanted.Part);

                    if (!wanted.IsDone(_machine.Value))
                    {
                        throw new UserException(what);
                    }

                    Add(new Line(LineKind.Done, $"{Support.Name} {wanted.Told}"));
                }

                return $"Done. {_machine.Value.Look()}";
            }).WithAllowedValues("step", [.. Machine.Steps.Select(s => s.Name)]),

            Tool.Of("SendPump", "Asks the customer if you may send them a new pump, for free. Only for a machine whose pump is worn out", () => change(() =>
            {
                if (_isPumpSent.Value)
                {
                    return "The pump is on its way already.";
                }

                if (!_machine.Value.IsPumpBroken)
                {
                    throw new UserException("This machine's pump is fine.");
                }

                MayAsk(Ask.Pump);
                _ask.Value = Ask.Pump;
                return "The card is on the customer's page. Nothing is sent before they say yes.";
            })),

            Tool.Of("CloseCase", "Closes the case and writes a note of it for the next time. In English, a few words each", (string what_was_wrong, string what_helped) => change(() =>
            {
                if (!_machine.Value.IsWell && !_isPumpSent.Value)
                {
                    throw new UserException("The machine has not made a good coffee yet. That comes first.");
                }

                if (!_isClosed.Value)
                {
                    _isClosed.Value = true;
                    _hand.Value = null;
                    Keep(new CaseNote(Today, Typed.Cut(what_was_wrong), Typed.Cut(what_helped)), began);
                    Add(new Line(LineKind.Done, "Case closed"));
                }

                return "The case is closed.";
            })),
        ];

        if (!isCall)
        {
            tools.Add(Tool.Of("Ring", "Rings the customer on the page they are on. The language is the one they write in", (string language) => change(() =>
            {
                _language = language;
                MayAsk(Ask.Ring);
                _ask.Value = Ask.Ring;
                return "It is ringing. Wait until they answer.";
            })).WithAllowedValues("language", [.. Support.Languages.Select(l => l.Name)]));
        }

        return tools;
    }

    private void MustSee()
    {
        if (_sharing.Value == Sharing.Nothing)
        {
            throw new UserException("You cannot see the machine. Call AskToLook first.");
        }
    }
}
