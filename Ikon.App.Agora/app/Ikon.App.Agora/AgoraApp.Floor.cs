// Each message is checked first. Until it passed, only the person who wrote it sees it. Then it goes into
// the log and the voice's conversation and updates the pace. The floor decides on each message, and again
// on a short timer while a message or finished work is waiting. The voice speaks only when the floor wakes it.
public partial class AgoraApp
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ReaderTimeout = TimeSpan.FromSeconds(4);

    private readonly object _paceGate = new();
    private readonly SemaphoreSlim _kick = new(0);
    private readonly Dictionary<string, MessageKind> _read = new();
    private readonly Dictionary<string, TurnReading> _lastReadings = new();
    private readonly HashSet<string> _reportedWork = new();
    // Started on first use from the log's clock, which a field initializer cannot read.
    private Pace? _pace;
    private long _answeredThrough;
    private DateTimeOffset _lastReading = DateTimeOffset.MinValue;
    private TurnClassifier? _reader;
    // A question the voice ended its turn without answering, usually because the AI could not be reached
    private readonly Reactive<bool> _unanswered = new(false);

    private Pace PaceNow()
    {
        lock (_paceGate)
        {
            return Current().SettleTo(Said.Now);
        }
    }

    private void UpdatePace(Func<Pace, Pace> change)
    {
        lock (_paceGate)
        {
            _pace = change(Current());
        }
    }

    // The caller holds _paceGate.
    private Pace Current() => _pace ??= Pace.Initial(Said.Now);

    // Messages that are being checked, and messages that did not pass the check. Each one is shown only to the person who wrote it.
    [ServerOnly]
    private readonly ReactiveList<Waiting> _waiting = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _sayOrder = new();
    private const int HeldKept = 3;

    /// <returns>Whether the message was taken to be checked. False when the person's day is used up, so the caller can give the words back.</returns>
    private async Task<bool> SayAsync(string user, string text, IReadOnlyList<(ComposerAttachment Shown, Content Part)>? files = null, Document? open = null)
    {
        text = Typed.Cut(text.Trim(), Typed.LongestMessage);

        if (text.Length == 0 || _voice is not { } voice)
        {
            return false;
        }

        var client = ReactiveScope.ClientIdOrNull;

        if (await TakeAsync(user, Use.Message) is { } enough)
        {
            Tell(client, enough);
            return false;
        }

        IReadOnlyList<string>? names = files is { Count: > 0 } ? [.. files.Select(f => Typed.Line(f.Shown.Name, Typed.LongestTitle) ?? "file")] : null;
        var waiting = new Waiting($"w{Guid.NewGuid():N}", user, text, names, Said.Now);
        _waiting.Add(waiting);
        // One person's messages are checked one after another, so they reach the room in the order they were written
        var order = _sayOrder.GetOrAdd(user, _ => new SemaphoreSlim(1, 1));
        await order.WaitAsync();

        try
        {
            var fit = await Guard.CheckAsync(Guard.Said(text, names));

            // The message is no longer in the list when the person deleted their data meanwhile
            if (!_waiting.Any(w => w.Id == waiting.Id) || IsGoneHere(user, waiting.At))
            {
                _waiting.RemoveAll(w => w.Id == waiting.Id);
                return true;
            }

            if (fit != Fit.Fine)
            {
                var held = fit == Fit.Refused
                    ? "Only you see this. It didn't pass the check, so the others and the AI don't get it."
                    : "Only you see this. It couldn't be checked just now, so the others and the AI don't get it. Send it again in a moment.";
                _waiting.ReplaceWhere(w => w.Id == waiting.Id, w => w with { Held = held });

                foreach (var old in _waiting.Where(w => w.UserId == user && w.Held is not null).Reverse().Skip(HeldKept).ToList())
                {
                    _waiting.RemoveAll(w => w.Id == old.Id);
                }

                return true;
            }

            var who = NameOf(user);
            _unanswered.Value = false;

            // The voice gets the words before the log does, so the floor never wakes it for a message it
            // has not received yet.
            await voice.SendAsync(text, files is { Count: > 0 } ? [.. files.Select(f => f.Part)] : null, lookingAt: open is null ? null : $"{open.Title} (id {open.Id})", from: who, fromId: user);
            // The line began when it was sent, so a deletion that came while it was checked takes it
            var line = Said.Add(LineKind.Person, who, text, names, userId: user, began: waiting.At);
            _waiting.RemoveAll(w => w.Id == waiting.Id);

            if (line is null)
            {
                // The AI was handed the words a moment ago, so its memory is cleared once more
                await ForgetWhatVoiceHeardAsync();
                return true;
            }
            var guess = TurnRules.Guess(text);
            Said.Mark(line.Id, TurnRules.ReplyStateOf(guess), guess);
            UpdatePace(s => s.OnPerson(line.At, guess));
            _kick.Release();
            return true;
        }
        finally
        {
            order.Release();
        }
    }

    // Shows a message to one person that is not an error, for example that they have reached the daily limit
    private void Tell(int? client, string note)
    {
        if (client is { } id)
        {
            _note.SetFor(id, note);
        }
    }

    private void StartFloor()
    {
        try
        {
            _reader = new TurnClassifier(new Decider(DecisionModel.Jev));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Without the reader the floor guesses each message's kind from its words.
            Log.Instance.Warning($"Agora room {RoomTag} runs its floor without Jev: {ex.GetType().Name}");
        }

        _ = Task.Run(FloorLoopAsync);
    }

    private async Task FloorLoopAsync()
    {
        var ct = app.StoppingToken;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _kick.WaitAsync(Tick, ct);
                await FloorStepAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // One step failed; the next tick reads the room again from the log.
                Log.Instance.Warning($"Agora room {RoomTag} floor step failed: {ex.GetType().Name}");
            }
        }
    }

    private async Task FloorStepAsync(CancellationToken ct)
    {
        if (_voice is not { } voice)
        {
            return;
        }

        var pending = Said.Lines.Where(l => l.Kind == LineKind.Person && l.Seq > _answeredThrough).ToList();
        var finished = voice.Work.Value.Where(w => w.State != LiveWorkState.Running && !_reportedWork.Contains(w.Id)).ToList();
        var running = voice.Work.Value.Any(w => w.State == LiveWorkState.Running);
        _floorWord.Value = voice.Working.Value ? "Speaking" : running ? "Working" : "Listening";

        if (pending.Count == 0 && finished.Count == 0)
        {
            return;
        }

        var now = Said.Now;
        var pace = PaceNow();
        var newest = pending.LastOrDefault();
        var quiet = newest is null ? now - pace.LastPerson : now - newest.At;

        // Jev reads the newest message again only while it is recent; after that, quiet time decides.
        if (newest is not null && (!_read.ContainsKey(newest.Id) || (now - _lastReading >= pace.Patience / 2 && quiet < pace.Patience * 2)))
        {
            await ReadRoomAsync(newest, pace, ct);
        }

        // A message the running work already took as steering was answered by the work.
        var kinds = pending.Select(l => l.ReplyState == ReplyState.Steered ? MessageKind.Statement : _read.TryGetValue(l.Id, out var k) ? k : l.Understood ?? MessageKind.Statement).ToList();
        var reading = newest is not null && _lastReadings.TryGetValue(newest.Id, out var r) ? r : new TurnReading(MessageKind.Statement, 0, 0);
        var moment = new TurnMoment(kinds, reading.Done, reading.Helps, quiet, pace.Patience,
            pace.LastAgent == DateTimeOffset.MinValue ? TimeSpan.MaxValue : now - pace.LastAgent,
            pending.Count == 0 ? TimeSpan.Zero : now - pending[0].At,
            voice.Working.Value,
            running,
            reading.Steers);
        var decision = TurnRules.Decide(moment);

        if (newest is not null)
        {
            Said.Explain(newest.Id, decision.Why);
        }

        switch (decision.Action)
        {
            // Stop ends the turn in progress as well as the work; the reply state (Stopped) says it was heard.
            case TurnAction.StopWork:
                StopAllWork();
                await voice.StopAsync();
                Settle(Said.Head);
                return;

            case TurnAction.Speak:
                Wake(voice, decision);
                return;
        }

        // Statements that needed no reply count as answered once 1.5 times the long wait has passed,
        // so the floor stops reading them again.
        if (newest is not null && kinds.All(k => k is not (MessageKind.Question or MessageKind.Request)) && now - pending[0].At >= TurnRules.LongWait * 1.5)
        {
            Settle(newest.Seq);
        }

        // The voice reports finished work at the next pause, not while someone is still writing.
        if (finished.Count > 0 && !voice.Working.Value && (pending.Count == 0 || quiet >= pace.Patience))
        {
            foreach (var work in finished)
            {
                _reportedWork.Add(work.Id);
            }

            Wake(voice, new TurnDecision(TurnAction.Speak, "Work finished"));
        }
    }

    private void Wake(Agent voice, TurnDecision decision)
    {
        lock (_turnGate)
        {
            // What the AI says and starts in this turn belongs to the person it answers, from when they wrote
            var asked = Said.Lines.LastOrDefault(l => l.Kind == LineKind.Person);
            _turn = new Turn(asked?.UserId, asked?.Since ?? Said.Now, Volatile.Read(ref _voiceEpoch));
        }

        Settle(Said.Head);
        _floorWord.Value = "Speaking";
        Log.Instance.Debug($"Agora room {RoomTag} gives the voice the floor: {decision.Why}");
        voice.Wake();
    }

    private void Settle(long through)
    {
        _answeredThrough = Math.Max(_answeredThrough, through);

        foreach (var line in Said.Lines.Where(l => l.Seq <= _answeredThrough))
        {
            _read.Remove(line.Id);
            _lastReadings.Remove(line.Id);
        }
    }

    private async Task ReadRoomAsync(RoomLine newest, Pace pace, CancellationToken ct)
    {
        _lastReading = Said.Now;
        TurnReading reading;

        if (_reader is null)
        {
            reading = new TurnReading(TurnRules.Guess(newest.Text), 0, 0);
        }
        else
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(ReaderTimeout);
                reading = await _reader.ReadAsync(DescribeRoom(newest, pace), timeout.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // If Jev is slow or fails, the kind is guessed from the words; quiet time still decides when the
                // person is done.
                Log.Instance.Debug($"Agora room {RoomTag} floor reading of {newest.Id} fell back to a guess: {ex.GetType().Name}");
                reading = new TurnReading(TurnRules.Guess(newest.Text), 0, 0);
            }
        }

        _lastReadings[newest.Id] = reading;

        // Running work takes only what the floor judged to be meant for it.
        if (_voice?.Work.Value.Any(w => w.State == LiveWorkState.Running) == true)
        {
            Said.SetForWork(newest.Id, reading.Steers >= 0.5 && reading.Kind is not (MessageKind.Question or MessageKind.Stop));
        }

        if (!_read.ContainsKey(newest.Id))
        {
            _read[newest.Id] = reading.Kind;
            var current = Said.Lines.FirstOrDefault(l => l.Id == newest.Id);

            if (current?.Understood is { } guessed && guessed != reading.Kind)
            {
                UpdatePace(s => s.Reclassify(guessed, reading.Kind));
            }

            if (current is not null && current.ReplyState is not (ReplyState.Steered or ReplyState.Answered or ReplyState.Stopped))
            {
                Said.Mark(newest.Id, TurnRules.ReplyStateOf(reading.Kind), reading.Kind);
            }
        }
    }

    private string DescribeRoom(RoomLine newest, Pace pace)
    {
        var running = _voice?.Work.Value.Where(w => w.State == LiveWorkState.Running).Select(w => w.Title).ToList() ?? [];
        return $"""
            A shared room where people talk with an AI that takes part in the work. The AI speaks only when it helps.
            The newest message from a person is {newest.Id}, from {newest.Who}, {(Said.Now - newest.At).TotalSeconds:0} seconds ago.
            This person usually writes again within {pace.Gap:0} seconds; {pace.Burst} message(s) in the current burst.
            The AI is {(_voice?.Working.Value == true ? "speaking now" : "quiet")}; work running: {(running.Count == 0 ? "none" : string.Join(", ", running))}.

            The conversation, oldest first:
            {Said.Transcript(14)}
            """;
    }
}
