/// <summary>The phones: calling in, talking on the air, and what the host makes of it.</summary>
public partial class NightLineApp
{
    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them. 'ikon model show' says what a model does
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    // What is held longer is cut off here, so one press never costs more than this much listening
    private static readonly TimeSpan LongestPress = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(12);

    /// <summary>A press of the button to talk that is held down now.</summary>
    /// <param name="WhyNot">Why nobody listens to it, or null. The day's count is asked when the press begins, and is known by the time it ends.</param>
    private sealed record Held(string UserId, Press Press, Task<string?> WhyNot);

    // A page opens its microphone once and then sends one press after another on it, so the sound's format is kept between presses
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), Held> _presses = new();

    // The pages whose last press is being written down. Until that is done, another press is not listened to, and the button says so
    private readonly ConcurrentDictionary<int, bool> _writingDown = new();

    // The database is asked at every press and every typed line, and nobody on the air does either this often
    private readonly Allowance _pressing = new(most: 8, TimeSpan.FromSeconds(30));
    private readonly Allowance _calling = new(most: 4, TimeSpan.FromSeconds(60));

    // What was said in the call that is on the air, for the host's next answer. It is gone when the call ends
    private readonly List<(string Caller, string Host)> _talk = [];

    private readonly ClientReactive<bool> _isTyping = new(false);

    /// <summary>Somebody takes a phone line. The call is counted for their day first, and when the count can't be saved they get no line.</summary>
    private async Task CallInAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        string? whyNot;

        lock (_gate)
        {
            whyNot = _station.WhyNotCallIn(client, userId);
        }

        if (whyNot != null)
        {
            throw new UserException(whyNot);
        }

        if (!_calling.Take(userId, DateTimeOffset.UtcNow))
        {
            throw new UserException("Give the phones a moment, and try again.");
        }

        if (await WhyNotAsync(userId, Costly.Call) is { } reason)
        {
            throw new UserException(reason);
        }

        Caller? caller;

        lock (_gate)
        {
            // The page may have been closed while the count was saved. A page that has gone is taken off the phones under this lock, so it can't take a line after that
            if (!_pages.ContainsKey(client))
            {
                return;
            }

            caller = _station.CallIn(client, userId);
        }

        if (caller == null)
        {
            throw new UserException("The lines filled up just now. Try again after this call.");
        }

        // Whoever calls a radio station listens to it
        _isTuned.SetFor(client, true);
        _problem.SetFor(client, null);
        Show();
    }

    private async Task HangUpAsync()
    {
        var client = ReactiveScope.ClientId;
        _isTyping.Value = false;
        DropPresses(client);
        Handle(Change(station => station.Leave(client)));
    }

    /// <summary>
    /// The app listens to the microphone itself, press by press. A page's stream of sound stays open between presses, so the first and the last frame of a press
    /// are what begins and ends it. Only the caller on the air is listened to, and only while their line is open: each such press is counted in the database
    /// when it begins, and no sound goes to the recognizer before the count has allowed it. Nobody else ever hears the sound.
    /// </summary>
    private void ListenToCallers()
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
        // A press that never ended is dropped, with the count it has cost. The station still holds the line open for it, and would refuse the new press
        if (_presses.TryRemove(key, out _))
        {
            lock (_gate)
            {
                _station.Release(key.Client);
            }
        }

        if (!_formats.TryGetValue(key, out var format))
        {
            return;
        }

        bool isTheirTurn;

        lock (_gate)
        {
            isTheirTurn = _station.Hold(key.Client);
        }

        // Sound from anybody who is not on the air with an open line is thrown away here: it is not kept, counted or recognised
        if (!isTheirTurn)
        {
            return;
        }

        var whyNot = _pressing.Take(userId, DateTimeOffset.UtcNow) ? WhyNotAsync(userId, Costly.Press) : Task.FromResult<string?>("The host can't keep up. Give her a moment.");
        _presses[key] = new Held(userId, new Press(format.Rate, format.Channels, LongestPress), whyNot);
        Show();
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
            ListenAsync(key.Client, talk).ObserveInBackground();
        }
        else
        {
            LetGo(key.Client);
        }
    }

    private void LetGo(int client)
    {
        lock (_gate)
        {
            _station.Release(client);
        }

        Show();
    }

    /// <summary>A page has left or hung up: what it held is forgotten, and its sound goes nowhere.</summary>
    private void DropPresses(int client)
    {
        foreach (var key in _presses.Keys.Where(k => k.Client == client).ToList())
        {
            _presses.TryRemove(key, out _);
        }

        if (app.Clients[client] == null)
        {
            foreach (var key in _formats.Keys.Where(k => k.Client == client).ToList())
            {
                _formats.TryRemove(key, out _);
            }
        }
    }

    /// <summary>The caller has let go of the button: when the day's count allows it, what they said is written down and heard.</summary>
    private async Task ListenAsync(int client, Held talk)
    {
        string? words;
        _writingDown[client] = true;
        Show();

        try
        {
            words = await WriteDownAsync(client, talk);
        }
        finally
        {
            _writingDown.TryRemove(client, out _);
        }

        if (words == null)
        {
            LetGo(client);
        }
        else
        {
            await HearAsync(client, talk.UserId, words);
        }
    }

    /// <returns>What the caller said, or null when there is nothing to hear. Then they have been told why, if there is something to tell.</returns>
    private async Task<string?> WriteDownAsync(int client, Held talk)
    {
        var reason = await talk.WhyNot;
        Log.Instance.Debug(string.Create(CultureInfo.InvariantCulture, $"A press to talk ended after {talk.Press.Length.TotalSeconds:0.0} s{(reason == null ? "" : " and was not listened to")}"));

        // The page may have been closed while the button was held
        if (app.Clients[client] == null)
        {
            return null;
        }

        if (reason != null)
        {
            // Nothing of the voice was sent on, and the person is told why
            _problem.SetFor(client, reason);
            return null;
        }

        float[] sound;

        lock (talk.Press)
        {
            sound = talk.Press.IsWorthHearing ? talk.Press.Sound() : [];
        }

        if (sound.Length == 0)
        {
            return null;
        }

        string text;

        try
        {
            using var recognizer = new SpeechRecognizer(Recognizer);
            text = (await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Samples = sound, SampleRate = talk.Press.Rate, ChannelCount = talk.Press.Channels, Language = "en" }).WaitAsync(LongestListening)).Text ?? "";
        }
        catch (Exception e)
        {
            // The person can say it again or type it. Their press stays counted, so nobody can go on pressing without a limit while the recognizer fails
            Log.Instance.Warning($"A press to talk of user {talk.UserId} was not written down: {e.GetType().Name}");
            _problem.SetFor(client, "The studio didn't catch that. Say it again, or type it.");
            return null;
        }

        // Noise comes back as a note in brackets, such as "(coughs)"
        var words = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim();

        if (!words.Any(char.IsLetterOrDigit))
        {
            _problem.SetFor(client, "The studio heard no words. Hold the button while you talk.");
            return null;
        }

        return words;
    }

    private async Task TypeAsync(string typed)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);

        if (typed.Trim() is not { Length: > 0 } said)
        {
            return;
        }

        if (!_mine.Value.MayTalk)
        {
            throw new UserException(_mine.Value.IsOnAir ? "Wait for the host, then say it." : "You are not on the air right now.");
        }

        if (!_pressing.Take(userId, DateTimeOffset.UtcNow))
        {
            throw new UserException("The host can't keep up. Give her a moment.");
        }

        if (await WhyNotAsync(userId, Costly.Typed) is { } reason)
        {
            throw new UserException(reason);
        }

        await HearAsync(client, userId, said);
    }

    /// <summary>
    /// The caller on the air has said or typed something. Their words are tidied and checked, for harm and for anything that could lead somebody to a person. Only then are they written on the paper for everybody,
    /// and only then does the host's AI read them. The host's answer is checked too before it is said. Whatever fails, the host has a ready line.
    /// </summary>
    private async Task HearAsync(int client, string userId, string said)
    {
        Turn? turn;
        var since = DateTimeOffset.UtcNow;
        var heard = Stopwatch.StartNew();

        lock (_gate)
        {
            turn = _station.Say(client);
        }

        if (turn == null)
        {
            if (app.Clients[client] != null)
            {
                _problem.SetFor(client, "You are not on the air right now.");
            }

            return;
        }

        Show();

        try
        {
            var words = Paper.Printable(said);
            var verdict = words == null ? Verdict.Refused : await JudgeAsync(words);

            // The second reader only gets what the first let through
            if (verdict == Verdict.Fine && words != null)
            {
                verdict = await ReachAsync(words);
            }

            if (verdict != Verdict.Fine || words == null)
            {
                await MissAsync(turn, client, verdict);
                return;
            }

            string history;
            int number;

            lock (_gate)
            {
                // The call may be over, and the person may have deleted their data while the check ran: then nothing of it is shown
                if (!_station.IsHearing(turn) || HasForgottenSince(userId, since))
                {
                    return;
                }

                Print(turn.Line, words, userId);
                number = _station.LinkNumber;
                history = string.Concat(_talk.Select(t => $"The caller said: «{t.Caller}»\nYou answered: {t.Host}\n"));
            }

            Show();
            string? answer = null;
            AudioClip? clip = null;

            if (await WhyNotAsync(userId, Costly.Answer) is { } whyNoAnswer)
            {
                // Their words went out, and the host answers with a ready line. Only the caller is told why
                if (app.Clients[client] != null)
                {
                    _problem.SetFor(client, whyNoAnswer);
                }
            }
            else
            {
                var (facts, told) = Night.CallBrief(_seed, number, DateTimeOffset.UtcNow, turn.Line, turn.Number + 1, turn.IsLast, words);
                var written = await ThinkAsync(Script.Answer, $"{facts}\n{history}The caller says: «{words}»");

                if (written != null && Lines.MayBeSaid(written, told) && await JudgeAsync(written) == Verdict.Fine)
                {
                    answer = written;
                    clip = Ears().Length > 0 ? await MakeClipAsync(written) : null;
                }
                else
                {
                    Log.Instance.Debug($"The host's own answer for line {turn.Line} was {(written == null ? "not written" : "not let through")}, so she says a ready line");
                }
            }

            if (answer == null)
            {
                answer = Lines.Filler(turn.IsLast, Interlocked.Increment(ref _said));
                clip = Ears().Length > 0 ? await ReadyClipAsync(answer) : null;
            }

            lock (_gate)
            {
                // An answer for a call that has ended or moved on is not said
                if (!_station.Answer(turn, clip == null ? Lines.ReadingSeconds(answer) : Seconds(clip)))
                {
                    return;
                }

                Log.Instance.Debug($"The host answered line {turn.Line} after {heard.ElapsedMilliseconds} ms");
                _talk.Add((words, answer));
                // The answer is about what the caller said, so it leaves the paper with their words
                Print(0, answer, userId);
            }

            Play(clip);
            Show();
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A turn of user {userId} on the air failed: {e.GetType().Name}");
            await MissAsync(turn, client, Verdict.NotChecked);
        }
    }

    /// <summary>What the caller said does not go out. Only they are told why. Everybody else hears the host ask them to say it again, or end the call.</summary>
    private async Task MissAsync(Turn turn, int client, Verdict verdict)
    {
        var done = Change(station => station.Unheard(turn));

        if (app.Clients[client] != null)
        {
            _problem.SetFor(client, verdict switch
            {
                Verdict.Heavy => "If you are having a hard night, please talk to somebody you trust, or call your local emergency number. Night Line is a made-up radio show and can't help the way a person can.",
                Verdict.NotChecked => "The studio couldn't check that just now, so it didn't go out. Try once more.",
                Verdict.Reachable => "That can't go out on the air: no contact details, links or names of private people. Try saying it without them.",
                _ => "That can't go out on the air. Try saying something else.",
            });
        }

        Handle(done);

        // The call goes on: the host asks for it again, in one of her ready lines
        if (done.Happened.Any(h => h is CallOpened))
        {
            var words = Lines.Repeat(Interlocked.Increment(ref _said));
            var clip = Ears().Length > 0 ? await ReadyClipAsync(words) : null;

            lock (_gate)
            {
                if (_station.OnAir?.Client != client)
                {
                    return;
                }

                Print(0, words, null);
            }

            Play(clip);
            Show();
        }
    }
}
