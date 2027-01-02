/// <summary>
/// Breaking in. The host of the session and the listeners they invited may stop the hosts at any moment, by holding the button or by typing.
/// What they ask passes a safety check before anybody else sees it or a host answers it. The app collects each press of the microphone itself:
/// a press is counted in the database when it begins, is cut off at its longest, and goes to the recognizer only after the button is let go and the count has allowed it.
/// </summary>
public partial class OnAirApp
{
    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    // What is held longer is cut off here, so one press never costs more than this much listening
    private static readonly TimeSpan LongestPress = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(12);

    // The programme waits this long at most for somebody who has the floor
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(40);

    /// <summary>A press of the button to talk that is held down now.</summary>
    /// <param name="WhyNot">Why nobody listens to it, or null. The day's count is asked when the press begins, and is known by the time it ends.</param>
    /// <param name="Hold">The floor as it was given to this press. What the press leads to is used only while this still counts.</param>
    private sealed record Held(string UserId, Press Press, Task<string?> WhyNot, Air.Hold Hold);

    private const string MovedOn = "The programme moved on before the hosts heard your question.";

    // A page opens its microphone once and then sends one press after another on it, so the sound's format is kept between presses
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), Held> _presses = new();

    // Every press and every typed question asks the database, so there is a limit that nobody who has something to ask will reach
    private readonly Allowance _asking = new(most: 10, TimeSpan.FromSeconds(30));

    // What is being typed. It is kept when it is refused, so nobody types it twice
    private readonly ClientReactive<string> _ask = new("");

    // For the measurement of a break-in: when the person finished asking, and whether the first sound since then has been noted
    private Stopwatch? _sinceAsked;
    private bool _isBridgeNoted;
    private int _questions;

    private void ListenToMicrophones()
    {
        Audio.AudioInputStreamBeginAsync += async args => _formats[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);

        Audio.AudioInputFrameAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);

            if (args.IsFirst)
            {
                BeginPress(key, args.ClientContext.UserId);
            }

            if (_presses.TryGetValue(key, out var talk))
            {
                lock (talk.Press)
                {
                    talk.Press.Add(args.Samples);
                }
            }

            if (args.IsLast)
            {
                EndPress(key, isHeard: true);
            }
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);
            _formats.TryRemove(key, out _);
            EndPress(key, isHeard: false);
        };
    }

    /// <summary>Why somebody can't break in now, or null. Call it with the gate held.</summary>
    private string? WhyNotBreakIn(string userId)
    {
        if (Now != Stage.OnAir || _programme == null || _programme.IsOver)
        {
            return "The hosts are not on the air.";
        }

        if (_audience.WhyNotBreakIn(userId, _owner) is { } reason)
        {
            return reason;
        }

        return _programme.Waiting >= Programme.MostWaiting ? "The hosts have questions waiting. Ask again in a moment." : null;
    }

    /// <summary>Stops whoever speaks, a ready line said to somebody else too, and gives the floor to the person. Call it with the gate held.</summary>
    /// <returns>Their hold on the floor, or null when nothing is on the air.</returns>
    private Air.Hold? TakeTheFloor(string userId)
    {
        var wasSpeaking = _speaking != null && _onAir != null;

        if (_air.Take(userId) is not { } hold)
        {
            return null;
        }

        _programme?.Cut(_onAir);

        // The sound stops here and not when the cancelled line notices: by then the next line may already be playing
        Silence();
        var show = _show.Value;
        var lines = show.Lines;

        if (wasSpeaking && lines.Count > 0 && lines[^1].Who is "nora" or "felix")
        {
            lines = lines.SetItem(lines.Count - 1, lines[^1] with { IsCut = true });
        }

        _show.Value = show with { Lines = lines, IsListening = true, IsSpeaking = false };
        return hold;
    }

    /// <summary>The person is done, with or without a question. When nobody else has the floor, the programme goes on. A hold that no longer counts changes nothing.</summary>
    private void GiveTheFloor(Air.Hold hold)
    {
        lock (_gate)
        {
            if (_air.Give(hold))
            {
                _show.Value = _show.Value with { IsListening = false };
            }
        }
    }

    private void BeginPress((int Client, string Stream) key, string userId)
    {
        // A press that never ended is dropped, and it stays counted
        if (_presses.TryRemove(key, out var stale))
        {
            GiveTheFloor(stale.Hold);
        }

        if (app.Clients[key.Client] == null || !_formats.TryGetValue(key, out var format))
        {
            return;
        }

        lock (_gate)
        {
            // Sound from anybody who may not break in is thrown away when its first frame arrives: it is not collected, counted or recognised
            if (WhyNotBreakIn(userId) is { } reason)
            {
                _problem.SetFor(key.Client, reason);
                return;
            }

            if (TakeTheFloor(userId) is not { } hold)
            {
                return;
            }

            var whyNot = _asking.Take(userId, DateTimeOffset.UtcNow) ? WhyNotAsync(userId, Costly.Talk) : Task.FromResult<string?>("You're asking very often. Wait a moment and try again.");
            _presses[key] = new Held(userId, new Press(format.Rate, format.Channels, LongestPress), whyNot, hold);
        }
    }

    /// <param name="isHeard">False when the page has gone, so that nobody is there to answer.</param>
    private void EndPress((int Client, string Stream) key, bool isHeard)
    {
        if (!_presses.TryRemove(key, out var talk))
        {
            return;
        }

        if (isHeard)
        {
            ListenAsync(key.Client, talk, Stopwatch.StartNew()).ObserveInBackground(e => Log.Instance.Error($"A press of user {talk.UserId} in studio {Tag} was lost: {e.GetType().Name}"));
        }
        else
        {
            GiveTheFloor(talk.Hold);
        }
    }

    /// <summary>A page has left: what it held is forgotten, and its sound goes nowhere.</summary>
    private void DropPresses(int client)
    {
        foreach (var key in _presses.Keys.Where(k => k.Client == client).ToList())
        {
            if (_presses.TryRemove(key, out var talk))
            {
                GiveTheFloor(talk.Hold);
            }
        }

        foreach (var key in _formats.Keys.Where(k => k.Client == client).ToList())
        {
            _formats.TryRemove(key, out _);
        }
    }

    /// <summary>Somebody has let go of the button: when the day's count allows it, what they said is written down and put to the hosts.</summary>
    /// <param name="sinceRelease">Runs from the moment the button was let go.</param>
    private async Task ListenAsync(int client, Held talk, Stopwatch sinceRelease)
    {
        try
        {
            var reason = await talk.WhyNot;
            Log.Instance.Debug($"A press of the microphone of user {talk.UserId} ended after {Seconds(talk.Press.Length.TotalSeconds)} s{(reason == null ? "" : " and was not listened to")}");

            // The page may have been closed while the button was held
            if (app.Clients[client] == null)
            {
                return;
            }

            if (reason != null)
            {
                // Nothing of the voice was sent on, and the person is told why
                _problem.SetFor(client, reason);
                return;
            }

            float[] sound;
            bool isCutOff;

            lock (talk.Press)
            {
                if (!talk.Press.IsWorthHearing)
                {
                    return;
                }

                (sound, isCutOff) = (talk.Press.Sound(), talk.Press.IsCutOff);
            }

            // The host who will answer speaks as soon as the button is let go, while the recognizer writes down what was said
            Task? bridge;

            lock (_gate)
            {
                bridge = _air.Holds(talk.Hold) && _programme != null && WhyNotBreakIn(talk.UserId) == null ? StartBridge(talk.Hold, sinceRelease) : null;
            }

            if (bridge == null)
            {
                // The programme ended or changed, or the invitation was taken back, while the button was held: the voice goes to no recognizer
                _problem.SetFor(client, MovedOn);
                return;
            }

            string text;

            try
            {
                using var recognizer = new SpeechRecognizer(Recognizer);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
                limit.CancelAfter(LongestListening);
                text = (await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Samples = sound, SampleRate = talk.Press.Rate, ChannelCount = talk.Press.Channels, Language = "en" }, limit.Token)
                    .WaitAsync(LongestListening)).Text ?? "";
            }
            catch (Exception e)
            {
                // The person can say it again or type it. Their press stays counted, so nobody can go on pressing without a limit while the recognizer fails
                Log.Instance.Warning($"A press of the microphone of user {talk.UserId} was not written down: {e.GetType().Name}");
                _problem.SetFor(client, "The hosts didn't catch that. Say it again, or type it.");
                return;
            }

            // Noise comes back as a note in brackets, such as "(coughs)"
            var words = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim();

            if (isCutOff)
            {
                // What came after the longest press went nowhere, and the person is told. A refusal of what was heard replaces this, and a question that goes through leaves it
                _problem.SetFor(client, "The hosts hear 20 seconds at a time, so they missed the end of what you said.");
            }

            if (words.Any(char.IsLetterOrDigit))
            {
                await PutToTheHostsAsync(talk.UserId, client, words, talk.Hold, sinceRelease, isSpoken: true, bridge, isCutOff);
            }
            else
            {
                await bridge;
                _problem.SetFor(client, "The hosts didn't catch that. Say it again, or type it.");
            }
        }
        finally
        {
            GiveTheFloor(talk.Hold);
        }
    }

    /// <summary>Somebody typed a question. Whoever speaks stops at once.</summary>
    private async Task AskAsync(string typed)
    {
        var (userId, client) = (ReactiveScope.UserId, ReactiveScope.ClientId);
        var words = string.Join(' ', typed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (words.Length == 0)
        {
            return;
        }

        if (Lines.WhyNotAsk(words) is { } unfit)
        {
            throw new UserException(unfit);
        }

        Air.Hold hold;

        lock (_gate)
        {
            if (WhyNotBreakIn(userId) is { } reason)
            {
                throw new UserException(reason);
            }

            if (!_asking.Take(userId, DateTimeOffset.UtcNow))
            {
                throw new UserException("You're asking very often. Wait a moment and try again.");
            }

            hold = TakeTheFloor(userId) ?? throw new UserException("The hosts are not on the air.");
        }

        var sinceSent = Stopwatch.StartNew();

        try
        {
            if (await WhyNotAsync(userId, Costly.Ask) is { } reason)
            {
                _problem.SetFor(client, reason);
                return;
            }

            if (await PutToTheHostsAsync(userId, client, words, hold, sinceSent, isSpoken: false, null, isCutOff: false))
            {
                _ask.SetFor(client, "");
            }
        }
        finally
        {
            GiveTheFloor(hold);
        }
    }

    /// <summary>
    /// Checks what somebody asked and, when it passes, shows it to everybody and has a host answer it. Meanwhile the host who will answer says a short line of their own.
    /// Whoever calls this holds the floor for the person and gives it back afterwards.
    /// </summary>
    /// <param name="hold">The floor as the person was given it when they began to ask. A question whose hold no longer counts goes nowhere: the programme ended or was replaced, the wait was given up, or they deleted their data.</param>
    /// <param name="saying">The ready line that the answering host has already begun, or null when none has.</param>
    /// <param name="isCutOff">The end of a long press is missing, which the page has said and goes on saying.</param>
    /// <returns>Whether the question went to the hosts.</returns>
    private async Task<bool> PutToTheHostsAsync(string userId, int client, string asked, Air.Hold hold, Stopwatch sinceAsked, bool isSpoken, Task? saying, bool isCutOff)
    {
        var words = asked.Length <= Lines.LongestQuestion ? asked : asked[..Lines.LongestQuestion];

        // An address or a telephone number in a question would stand on every page
        if (Lines.WhyNotAsk(words) is { } unfit)
        {
            if (saying != null)
            {
                await saying;
            }

            _problem.SetFor(client, unfit);
            return false;
        }

        Task bridge;

        lock (_gate)
        {
            if (!_air.Holds(hold) || _programme == null || WhyNotBreakIn(userId) is not null)
            {
                _problem.SetFor(client, MovedOn);
                return false;
            }

            bridge = saying ?? StartBridge(hold, sinceAsked);
        }

        var check = await CheckAsync(userId, words);

        if (check != Checked.Passed)
        {
            await bridge;

            // Words that are refused are shown to nobody, and words that nobody could check go nowhere either. Only whoever asked is told
            _problem.SetFor(client, check == Checked.Refused ? "The hosts can't take that question on the air." : "Your question couldn't be checked right now, so the hosts didn't get it. Try again in a moment.");
            return false;
        }

        lock (_gate)
        {
            // The programme may have ended, or the person may have deleted their data, while the question was checked
            if (!_air.Holds(hold) || _programme == null || WhyNotBreakIn(userId) is not null || _programme.Answer(++_questions) is not { } cue)
            {
                _problem.SetFor(client, MovedOn);
                return false;
            }

            var show = _show.Value;
            var segment = show.Order[Math.Clamp(show.Segment, 0, show.Order.Count - 1)];
            var id = ++_lineIds;
            var stop = CancellationTokenSource.CreateLinkedTokenSource(_run?.Token ?? app.StoppingToken);
            _asked[cue.Question] = new Asked(userId, id, cue.Number, [], stop);
            var listener = userId == _owner ? 0 : _audience.Find(userId)?.Number ?? 0;
            _show.Value = show with { Lines = Trim(show.Lines.Add(new LineView(id, userId == _owner ? "host" : "listener", listener, words, show.Segment, 0, "question", false))) };

            // The hosts say what a document says. A question that asks what to do gets a ready line that says so, and no model's answer
            _ready[cue.Number] = Lines.AsksForAdvice(words)
                ? Task.FromResult(new Ready(Plain.NoAdvice, 0, "answer", ClipAsync(Hosts.Of(cue.Who), Plain.NoAdvice)))
                : AnswerAsync(cue, _source, segment, _tone, userId, client, words, stop.Token);
            Log.Instance.Debug($"A {(isSpoken ? "spoken" : "typed")} question in studio {Tag} was checked {Seconds(sinceAsked.Elapsed.TotalSeconds)} s after it was asked");
        }

        // The answer is written while the host says their ready line. The floor stays the person's until that line is over
        await bridge;

        if (!isCutOff)
        {
            // Whatever the page said about an earlier question is over
            _problem.SetFor(client, null);
        }

        return true;
    }

    /// <summary>Starts the ready line of the host who will answer, for whoever has the floor. Call it with the gate held.</summary>
    private Task StartBridge(Air.Hold hold, Stopwatch sinceAsked)
    {
        if (_programme == null || _air.BeginFor(hold) is not { } sound)
        {
            return Task.CompletedTask;
        }

        _sinceAsked = sinceAsked;
        _isBridgeNoted = false;
        var stop = _sounding[sound] = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        return BridgeAsync(sound, stop, Hosts.Of(_programme.WouldAnswer()), Plain.Bridge(_questions));
    }

    /// <summary>
    /// The host who will answer says a ready line at once, so the person hears that they were heard. It names nothing that they said.
    /// It ends when the programme stops or changes, and when somebody else takes the floor.
    /// </summary>
    private async Task BridgeAsync(Air.Sound sound, CancellationTokenSource stop, Presenter host, string words)
    {
        try
        {
            var voice = ClipAsync(host, words);
            var ears = Ears();

            if (ears.Length == 0 || await voice.WaitAsync(TimeSpan.FromSeconds(3), stop.Token) is not { } clip)
            {
                return;
            }

            Task<AudioPlaybackOutcome> playing;

            lock (_gate)
            {
                // The studio may have gone off the air, or the floor to somebody else, while the voice loaded
                if (!_air.MayPlay(sound))
                {
                    return;
                }

                _show.Value = _show.Value with { Speaker = host.Key, IsSpeaking = true };

                if (_sinceAsked is { } since && !_isBridgeNoted)
                {
                    _isBridgeNoted = true;
                    Log.Instance.Info($"Break-in in studio {Tag}: a host spoke {Seconds(since.Elapsed.TotalSeconds)} s after the person finished");
                }

                playing = Audio.Play(MediaTargets.To(ears), clip, new PlayOptions { Slot = Slot, Mode = AudioMixMode.Replace, Analyzers = [_levels] }).Completion;
            }

            await playing.WaitAsync(TimeSpan.FromSeconds(6), stop.Token);
        }
        catch (Exception e)
        {
            // The answer comes anyway
            Log.Instance.Debug($"A bridge line in studio {Tag} was not said to its end: {e.GetType().Name}");
        }
        finally
        {
            lock (_gate)
            {
                var wasPlaying = _air.MayPlay(sound);
                _air.End(sound);
                _sounding.Remove(sound);

                if (wasPlaying && _speaking == null)
                {
                    _show.Value = _show.Value with { IsSpeaking = false };
                }
            }

            stop.Dispose();
        }
    }

    /// <summary>Writes down when the answer to a break-in begins to be said.</summary>
    private void NoteFirstSound(Cue cue)
    {
        if (cue.Kind != CueKind.Answer)
        {
            return;
        }

        lock (_gate)
        {
            if (_sinceAsked is { } since)
            {
                Log.Instance.Info($"Break-in in studio {Tag}: the answer began {Seconds(since.Elapsed.TotalSeconds)} s after the person finished");
                _sinceAsked = null;
            }
        }
    }
}
