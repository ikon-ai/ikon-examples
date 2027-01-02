/// <summary>An answer as the page of whoever asked shows it. Nobody else gets it.</summary>
/// <param name="Text">Null while the shift lead is still listening or looking.</param>
/// <param name="Line">The line whose chart is lit, or -1.</param>
public sealed record AnswerView(int Number, string Question, string? Text, bool IsFromReadings, int Line, Gauge? Gauge);

/// <summary>
/// Asking the shift lead, by typing or by holding the button and speaking. A question is checked before any model reads it, the answer is held to the readings before it is shown,
/// and both stay on the page of whoever asked. The app collects each press of the microphone itself: a press is counted in the database when it begins, is cut off at its longest,
/// and goes to the recognizer only after the button is let go and the count has allowed it.
/// </summary>
public partial class TelltaleApp
{
    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;
    private const string AnswerSlot = "answer";

    // What is held longer is cut off here, so one press never costs more than this much listening
    private static readonly TimeSpan LongestPress = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(12);

    /// <param name="WhyNot">Why nobody listens to it, or null. The day's count is asked when the press begins, and is known by the time it ends.</param>
    private sealed record Held(string UserId, Press Press, Task<string?> WhyNot);

    // A page opens its microphone once and then sends one press after another on it, so the sound's format is kept between presses
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), Held> _presses = new();

    // Every question asks the database, so there is a limit that nobody who has something to ask will reach
    private readonly Allowance _asks = new(most: 8, TimeSpan.FromSeconds(30));

    // The question that each page is waiting for an answer to, by its number. An answer is shown only while its number is still the page's
    private readonly ConcurrentDictionary<int, int> _asking = new();
    private int _questions;

    // The pages that are asking or being answered. The shift lead's own sentences are not played to them meanwhile, so the two voices don't talk at once
    private readonly ConcurrentDictionary<int, bool> _answering = new();

    // What is being typed. It is kept when it is refused, so nobody types it twice
    private readonly ClientReactive<string> _ask = new("");
    private readonly ClientReactive<AnswerView?> _answer = new(null);

    private const string OneAtATime = "Ask one question at a time. The shift lead is still answering your last question.";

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

    private void BeginPress((int Client, string Stream) key, string userId)
    {
        // A press that never ended is dropped, and it stays counted
        _presses.TryRemove(key, out _);

        if (app.Clients[key.Client] == null)
        {
            return;
        }

        if (!_formats.TryGetValue(key, out var format))
        {
            // Without it the sound can't be read. The person is told, and not left talking to nobody
            _problem.SetFor(key.Client, "The microphone isn't ready. Reload the page, or type your question.");
            return;
        }

        // Sound that nobody will listen to is thrown away when its first frame arrives: it is not collected, counted or recognised
        if (_asking.ContainsKey(key.Client))
        {
            _problem.SetFor(key.Client, OneAtATime);
            return;
        }

        lock (_gate)
        {
            if (_watch == null || _wall.Value.Phase != Phase.Running)
            {
                return;
            }
        }

        // Whoever asks is not talked over by the shift lead
        HushFor(key.Client);
        var whyNot = _asks.Take(userId, DateTimeOffset.UtcNow) ? WhyNotAsync(userId, Costly.Talk) : Task.FromResult<string?>("You're asking very often. Wait a moment and try again.");
        _presses[key] = new Held(userId, new Press(format.Rate, format.Channels, LongestPress), whyNot);
    }

    /// <param name="isHeard">False when the page has gone, so that nobody is there to answer.</param>
    private void EndPress((int Client, string Stream) key, bool isHeard)
    {
        if (!isHeard && !_asking.ContainsKey(key.Client))
        {
            _answering.TryRemove(key.Client, out _);
        }

        if (_presses.TryRemove(key, out var talk) && isHeard)
        {
            ListenAsync(key.Client, talk).ObserveInBackground(e => Log.Instance.Error($"A press of user {talk.UserId} in plant {Tag} was lost: {e.GetType().Name}"));
        }
    }

    /// <summary>
    /// What a page held and asked is forgotten, and its sound goes nowhere. The format of its microphone is kept: the page may stay open (its person deleted their data on somebody else's plant),
    /// and its next press arrives on the same stream.
    /// </summary>
    private void DropPresses(int client)
    {
        foreach (var key in _presses.Keys.Where(k => k.Client == client).ToList())
        {
            _presses.TryRemove(key, out _);
        }

        _asking.TryRemove(client, out _);
        _answering.TryRemove(client, out _);
    }

    /// <summary>The shift lead's own sentence stops on a page that asks, and none is played to it until its answer has been said.</summary>
    private void HushFor(int client)
    {
        _answering[client] = true;
        Audio.Stop(MediaTargets.To(client), Slot);
    }

    /// <summary>Whether a question is still wanted: its person has not asked something else, left or deleted their data. Asked before each service that the question would go to.</summary>
    private bool IsStillAsked(int client, int number) => app.Clients[client] != null && _asking.TryGetValue(client, out var current) && current == number;

    /// <summary>Somebody has let go of the button: when the day's count allows it, what they said is written down and answered.</summary>
    private async Task ListenAsync(int client, Held talk)
    {
        float[] sound;

        lock (talk.Press)
        {
            // A slip of the thumb: counted, and sent nowhere
            if (!talk.Press.IsWorthHearing)
            {
                if (!_asking.ContainsKey(client))
                {
                    _answering.TryRemove(client, out _);
                }

                return;
            }

            sound = talk.Press.Sound();
        }

        var number = Interlocked.Increment(ref _questions);

        if (!_asking.TryAdd(client, number))
        {
            _problem.SetFor(client, OneAtATime);
            return;
        }

        var isSpoken = false;

        try
        {
            // The page shows at once that it was heard
            _answer.SetFor(client, new AnswerView(number, "", null, false, -1, null));

            if (await talk.WhyNot is { } reason)
            {
                // Nothing of the voice was sent on, and the person is told why
                Tell(client, number, "", reason);
                return;
            }

            string text;

            // Deleted or gone while the count was taken: the voice goes to no recognizer
            if (!IsStillAsked(client, number))
            {
                return;
            }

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
                Tell(client, number, "", "I didn't catch that. Say it again, or type it.");
                return;
            }

            var question = Question(text);

            if (question.Length == 0)
            {
                Tell(client, number, "", "I didn't catch that. Say it again, or type it.");
                return;
            }

            isSpoken = await AnswerAsync(client, talk.UserId, question, number, isTyped: false);
        }
        finally
        {
            _asking.TryRemove(new KeyValuePair<int, int>(client, number));

            if (!isSpoken)
            {
                _answering.TryRemove(client, out _);
            }
        }
    }

    private static string Question(string? text)
    {
        // Cut between two characters, never inside one that takes two places
        return Ground.Whole(Ground.Tidy(text), Answers.LongestQuestion);
    }

    /// <summary>A typed question. The answer comes later, on this page only, and the page's other buttons do not wait for it.</summary>
    private async Task AskAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var question = Question(_ask.Value);

        if (question.Length == 0)
        {
            return;
        }

        if (!_asks.Take(userId, DateTimeOffset.UtcNow))
        {
            throw new UserException("You're asking very often. Wait a moment and try again.");
        }

        var number = Interlocked.Increment(ref _questions);

        if (!_asking.TryAdd(client, number))
        {
            throw new UserException(OneAtATime);
        }

        _problem.Value = null;
        _ask.Value = "";
        _isErased.Value = false;
        _answer.Value = new AnswerView(number, question, null, false, -1, null);
        HushFor(client);

        async Task Run()
        {
            var isSpoken = false;

            try
            {
                isSpoken = await AnswerAsync(client, userId, question, number, isTyped: true);
            }
            finally
            {
                _asking.TryRemove(new KeyValuePair<int, int>(client, number));

                if (!isSpoken)
                {
                    _answering.TryRemove(client, out _);
                }
            }
        }

        Run().ObserveInBackground(e => Log.Instance.Error($"A question of user {userId} in plant {Tag} was lost: {e.GetType().Name}"));
    }

    /// <summary>Shows something to whoever asked, unless they have asked something else, left or deleted their data since.</summary>
    private void Tell(int client, int number, string question, string? text, bool isFromReadings = false, int line = -1, Gauge? gauge = null)
    {
        if (app.Clients[client] != null && _asking.TryGetValue(client, out var current) && current == number)
        {
            _answer.SetFor(client, new AnswerView(number, question, text, isFromReadings, line, gauge));
        }
    }

    /// <summary>A typed question that got no answer goes back into its field, unless its person has typed something else since, so nobody types it twice.</summary>
    private void GiveBack(int client, string question, bool isTyped)
    {
        if (isTyped && app.Clients[client] != null && _ask.ValueFor(client).Length == 0)
        {
            _ask.SetFor(client, question);
        }
    }

    /// <returns>Whether the answer is being said aloud to the page.</returns>
    private async Task<bool> AnswerAsync(int client, string userId, string question, int number, bool isTyped)
    {
        var clock = Stopwatch.StartNew();

        if (isTyped && await WhyNotAsync(userId, Costly.Ask) is { } limit)
        {
            Tell(client, number, question, limit);
            GiveBack(client, question, isTyped);
            return false;
        }

        // Before each service the question would go to: whoever deleted their data or left meanwhile has asked nothing
        if (!IsStillAsked(client, number))
        {
            return false;
        }

        // What somebody typed or said is read by a safety model before any other model gets it. What can't be checked is not answered
        var passed = await CheckAsync(userId, question);

        if (passed != Checked.Passed)
        {
            Tell(client, number, "", passed == Checked.Refused ? "I can't take that question. Ask about the plant." : "Questions can't be checked right now, so I won't answer. Try again in a moment.");

            if (passed == Checked.NotChecked)
            {
                GiveBack(client, question, isTyped);
            }

            return false;
        }

        Sheet sheet;
        int shift;

        lock (_gate)
        {
            if (_watch == null || _wall.Value.Phase != Phase.Running)
            {
                Tell(client, number, question, Answers.NotNow);
                GiveBack(client, question, isTyped);
                return false;
            }

            sheet = Answers.Of(_watch);
            shift = _shift;
        }

        // A spoken question is on the page from here on, so its person sees what was understood
        Tell(client, number, question, null);
        string? say = null;
        string? refused = null;
        AnswerForm? form = null;
        var wasRefused = false;

        for (var attempt = 1; attempt <= 2 && say == null; attempt++)
        {
            if (!IsStillAsked(client, number))
            {
                return false;
            }

            form = await ThinkAsync<AnswerForm>(userId, Answers.Voice, Answers.VoiceFor(sheet, question, refused), LongestThought, app.StoppingToken);

            if (form == null)
            {
                Tell(client, number, question, Answers.NotNow);
                GiveBack(client, question, isTyped);
                return false;
            }

            if (!form.Shown || string.IsNullOrWhiteSpace(form.Say))
            {
                break;
            }

            var written = Ground.Tidy(form.Say);
            refused = Answers.WhyNot(written, sheet);
            wasRefused |= refused != null;
            say = refused == null ? written : null;

            if (refused != null)
            {
                // The answer is a model's, so the log gets only that it was refused
                Log.Instance.Debug($"An answer in plant {Tag} was not given as written, attempt {attempt}");
            }
        }

        // An answer that could not be held to the readings twice is not given. That is said as what it is, and not as the readings lacking it
        var isFromReadings = say != null;
        say ??= wasRefused ? Answers.NotHeld : Answers.NotShown;
        var (line, gauge) = (-1, (Gauge?)null);

        if (isFromReadings && form != null)
        {
            // The chart that is lit is of a line the answer names, or nothing is lit
            var named = Ground.FiguresOf(say).Figures.Where(f => f.IsLine).Select(f => (int)f.Value).Distinct().ToList();
            line = named.Contains(form.Line) ? form.Line - 1 : named.Count == 1 ? named[0] - 1 : -1;
            gauge = line < 0 ? null : Answers.GaugeOf(form.Sensor);
        }

        var clip = IsStillAsked(client, number) && _hears.ValueFor(client) ? await VoiceAsync(say, userId, app.StoppingToken, always: true) : null;

        lock (_gate)
        {
            if (shift != _shift)
            {
                // The figures in the answer are of a shift that is over
                Tell(client, number, question, "The shift changed while I looked. Ask again.");
                GiveBack(client, question, isTyped);
                return false;
            }
        }

        if (!IsStillAsked(client, number))
        {
            return false;
        }

        Tell(client, number, question, say, isFromReadings, line, gauge);

        // For the measurement of how long an answer takes. Nothing of the question or the answer is in it
        Log.Instance.Debug(string.Create(CultureInfo.InvariantCulture, $"A {(isTyped ? "typed" : "spoken")} question in plant {Tag} was answered after {clock.Elapsed.TotalSeconds:0.0} s, {(isFromReadings ? "from the readings" : "with no answer in the readings")}{(clip == null ? "" : ", aloud")}"));
        PutAwayLaterAsync(client, number).ObserveInBackground();

        if (clip == null)
        {
            return false;
        }

        // The shift lead's own sentences come back to this page when the answer has been said, or an alarm has cut in on it
        var said = Audio.Play(MediaTargets.To(client), clip, new PlayOptions { Slot = AnswerSlot, Mode = AudioMixMode.Replace }).Completion;
        AfterAsync(said, client).ObserveInBackground();
        return true;
    }

    private async Task AfterAsync(Task said, int client)
    {
        try
        {
            await said.WaitAsync(LongestLine, app.StoppingToken);
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException)
        {
            // The page hears the shift lead again either way
        }

        _answering.TryRemove(client, out _);
    }

    // An answer is about the readings of the moment it was given, so it does not stay on the page for long
    private static readonly TimeSpan AnswerStays = TimeSpan.FromSeconds(90);

    private async Task PutAwayLaterAsync(int client, int number)
    {
        await Task.Delay(AnswerStays, app.StoppingToken);

        if (app.Clients[client] != null && _answer.ValueFor(client)?.Number == number)
        {
            _answer.SetFor(client, null);
        }
    }

    private async Task CloseAnswerAsync()
    {
        _answer.Value = null;
        Audio.Stop(MediaTargets.To(ReactiveScope.ClientId), AnswerSlot);
        _answering.TryRemove(ReactiveScope.ClientId, out _);
    }
}
