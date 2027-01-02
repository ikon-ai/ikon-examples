/// <summary>A call on the page. It continues the case: what was written is known, and what is said joins the same conversation.</summary>
public partial class AlongsideApp
{
    private static readonly TimeSpan LongestCall = TimeSpan.FromMinutes(10);

    private sealed record Talk(PageCall Call, PageLine Line, VoiceConversation Conversation, int ClientSessionId, IReadOnlyList<Line> Before)
    {
        public List<(DateTime At, Line Line)> Done { get; } = [];
    }

    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _microphones = new();
    private readonly Lock _callLock = new();
    private Talk? _talk;

    // The pages that were closed. A handful for one person, and gone with the instance
    private readonly HashSet<int> _left = [];

    private readonly Reactive<int?> _caller = new(null);

    // A new value puts a new button on the page, which lets go of the microphone when the call has ended
    private readonly Reactive<int> _callNumber = new(0);

    private void ListenToMicrophones()
    {
        Audio.AudioInputStreamBeginAsync += async args => _microphones[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);
        Audio.AudioInputStreamEndAsync += async args => _microphones.TryRemove((args.ClientSessionId, args.StreamId), out _);

        Audio.AudioInputFrameAsync += async args =>
        {
            if (_talk is { } talk && talk.ClientSessionId == args.ClientSessionId && _microphones.TryGetValue((args.ClientSessionId, args.StreamId), out var microphone))
            {
                talk.Call.Hear(args.Samples, microphone.Rate, microphone.Channels);
            }
        };
    }

    private async Task CallAsync(int clientSessionId)
    {
        if (_talk == null && await UseAsync(used => used.WhyNotCall, used => used.WithMinute()) is { } reason)
        {
            // A new button, so that the microphone this press opened closes again
            _callNumber.Value++;
            throw new UserException(reason);
        }

        Talk talk;

        lock (_callLock)
        {
            switch (CallRules.For(clientSessionId, _talk?.ClientSessionId, _left.Contains(clientSessionId)))
            {
                case Ring.Elsewhere:
                    throw new UserException("You are already on a call on another screen.");
                case Ring.Same or Ring.Gone:
                    return;
            }

            var before = _lines.Value;
            var agent = new VoiceAgent
            {
                Persona = Support.Persona(isCall: true, _language),
                Language = Support.LanguageOf(_language),
                Greeting = Support.Greeting(_language, isKnown: before.Count > 0),
                ToolsNow = turn => Tools(async change =>
                {
                    // The agent acts only after the customer has finished speaking
                    await turn.ConfirmedAsync();
                    return change();
                }, isCall: true),
                Facts = () => $"{Facts()}\n{(before.Count == 0 ? "" : $"What you wrote with each other before the call:\n{Written(before)}")}",
                OverseerBrief = $"A support call about a coffee machine.\n{Support.Manual}",
                OverseerFacts = Facts,
                Goals = ["Find out what is wrong with the machine", "Get it mended, step by step", "See it make a good coffee, or get a new pump on its way"],
            };
            var call = new PageCall(Audio, clientSessionId);
            var line = new PageLine(call, new PhoneLine(call, agent, CallTuning.For(agent)), new PageVoice(call, agent.Language));

            // Held by this app and not by app.Voice, which has no way to give a conversation its judge
            talk = _talk = new Talk(call, line, new VoiceConversation(line, agent) { Judge = new PauseJudge() }, clientSessionId, before);
        }

        _ask.Value = Ask.Nothing;
        _caller.Value = clientSessionId;
        Task.Run(() => FollowAsync(talk)).ObserveInBackground();
    }

    /// <summary>The page was closed, and its call ends. The lock makes a call that is just beginning see it.</summary>
    private void Leave(int clientSessionId)
    {
        lock (_callLock)
        {
            _left.Add(clientSessionId);
        }

        HangUp(clientSessionId);
    }

    private void HangUp(int clientSessionId)
    {
        if (_talk is { } talk && talk.ClientSessionId == clientSessionId)
        {
            talk.Call.End();
        }
    }

    private async Task FollowAsync(Talk talk)
    {
        await using var work = await app.BackgroundWork.StartAsync(LongestCall + TimeSpan.FromMinutes(2), "call");
        using var longest = new CancellationTokenSource(LongestCall);
        await using var tooLong = longest.Token.Register(talk.Call.End);

        // The conversation takes seconds to finish its last turn, and the person who hung up shouldn't wait for it
        await using var ended = talk.Call.Ended.Register(Finish);
        CountMinutesAsync(talk).ObserveInBackground();

        // A conversation that could not begin tells nobody, so this stops waiting for what happens on it
        using var broken = new CancellationTokenSource();
        var held = HoldAsync(talk, broken);

        try
        {
            await foreach (var happened in talk.Conversation.WithCancellation(broken.Token))
            {
                if (happened is Snapshot { State: var state } && _talk == talk)
                {
                    _lines.Value = [.. talk.Before, .. Captions(state, talk)];
                }
            }
        }
        catch (OperationCanceledException) when (broken.IsCancellationRequested)
        {
            // Said by HoldAsync
        }
        finally
        {
            talk.Call.End();
            await held;
        }
    }

    private static async Task HoldAsync(Talk talk, CancellationTokenSource broken)
    {
        try
        {
            // Off the thread that follows the call
            await Task.Yield();
            await talk.Conversation.RunAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            // RunAsync ends an ordinary call itself, however it went. Only a call that could not begin comes here
            Log.Instance.Warning($"Call {talk.Call.CallId} could not be held: {e.GetType().Name}");
            talk.Call.End();
            broken.Cancel();
        }
    }

    /// <summary>The call's first minute was taken when it began. Each further minute is taken as it begins, and the call ends when none is left.</summary>
    private async Task CountMinutesAsync(Talk talk)
    {
        while (true)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), talk.Call.Ended);
            }
            catch (OperationCanceledException)
            {
                // The call is over
                return;
            }

            if (await UseAsync(used => used.WhyNotCall, used => used.WithMinute()) is { } reason)
            {
                talk.Call.End();
                Add(new Line(LineKind.Done, reason));
                return;
            }
        }
    }

    private void Finish()
    {
        _talk = null;
        _caller.Value = null;
        _sharing.Value = Sharing.Nothing;
        _hand.Value = null;
        _callNumber.Value++;

        if (_lines.Value.Count > 0)
        {
            Add(new Line(LineKind.Done, "Call ended"));
        }
    }

    private List<Line> Captions(CallSnapshot state, Talk talk)
    {
        lock (_caseLock)
        {
            var said = state.Lines.Where(l => l.Text.Length > 0).Select(l => (At: l.AtUtc, Line: new Line(l.FromCaller ? LineKind.Person : LineKind.Agent, l.Text)));
            var lines = said.Concat(talk.Done).OrderBy(l => l.At).Select(l => l.Line).ToList();

            // What the person is saying now. The recognizer may still change it
            if (state.Pulse.Interim is { Length: > 0 } saying && lines.LastOrDefault(l => l.Kind == LineKind.Person)?.Text.EndsWith(saying, StringComparison.Ordinal) != true)
            {
                lines.Add(new Line(LineKind.Person, saying));
            }

            return lines;
        }
    }
}
