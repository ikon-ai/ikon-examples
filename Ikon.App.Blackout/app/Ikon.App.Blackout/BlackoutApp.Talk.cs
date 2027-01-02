/// <summary>Talking to the voice on the intercom: by holding the button, or by typing.</summary>
public partial class BlackoutApp
{
    // Claude on Amazon Bedrock, as for the camera: nothing of a call is kept, and nothing is trained on
    private const LLMModel Mind = LLMModel.Claude55Haiku;

    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them. 'ikon model show' says what a model does
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    private const int LongestSaid = 300;

    // An answer that comes later than this, its safety check included, is about a game that has moved on. Nobody else can talk to the voice meanwhile
    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(6);

    private readonly ClientReactive<bool> _isTyping = new(false);

    // What is held longer is cut off here, so one press never costs more than this much listening
    private static readonly TimeSpan LongestPress = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(12);

    /// <summary>A press of the button to talk that is held down now.</summary>
    /// <param name="WhyNot">Why nobody listens to it, or null. The day's count is asked when the press begins, and is known by the time it ends.</param>
    private sealed record Held(string UserId, Press Press, Task<string?> WhyNot);

    // A page opens its microphone once and then sends one press after another on it, so the sound's format is kept between presses
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), Held> _presses = new();

    // The database is asked at every press, and nobody presses this often to say something
    private readonly Allowance _pressing = new(most: 12, TimeSpan.FromSeconds(30));

    private readonly Allowance _words = new(most: 8, TimeSpan.FromSeconds(40));

    /// <summary>
    /// The app listens to the microphone itself, press by press. A page's stream of sound stays open between presses, so the first and the last frame of a press
    /// are what begins and ends it: each press is counted in the database when it begins, and no sound goes to the recognizer before the count has allowed it.
    /// </summary>
    private void ListenToRoom()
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
        // A press that never ended is dropped, with the count it has cost
        _presses.TryRemove(key, out _);

        if (!_seats.ContainsKey(key.Client) || !_formats.TryGetValue(key, out var format))
        {
            return;
        }

        var whyNot = _pressing.Take(userId, DateTimeOffset.UtcNow) ? WhyNotAsync(userId, Costly.Talk) : Task.FromResult<string?>("The voice can't keep up. Give it a moment.");
        _presses[key] = new Held(userId, new Press(format.Rate, format.Channels, LongestPress), whyNot);

        // The voice goes quiet under somebody who talks to it, for as long as the button is held
        Audio.SetSlotVolume(MediaTargets.To(key.Client), VoiceSlot, QuietVolume(isPressed: true));
    }

    /// <param name="isHeard">False when the page has gone, so that nobody is there to answer.</param>
    private void EndPress((int Client, string Stream) key, bool isHeard)
    {
        if (!_presses.TryRemove(key, out var talk))
        {
            return;
        }

        Audio.SetSlotVolume(MediaTargets.To(key.Client), VoiceSlot, QuietVolume(isPressed: false));

        if (isHeard)
        {
            ListenAsync(key.Client, talk).ObserveInBackground();
        }
    }

    private static float QuietVolume(bool isPressed) => isPressed ? 0.15f : 1;

    /// <summary>A page has left: what it held is forgotten, and its sound goes nowhere.</summary>
    private void DropPresses(int client)
    {
        foreach (var key in _presses.Keys.Where(k => k.Client == client).ToList())
        {
            _presses.TryRemove(key, out _);
        }

        foreach (var key in _formats.Keys.Where(k => k.Client == client).ToList())
        {
            _formats.TryRemove(key, out _);
        }
    }

    /// <summary>Somebody has let go of the button: when the day's count allows it, what they said is written down and the voice hears it.</summary>
    private async Task ListenAsync(int client, Held talk)
    {
        var reason = await talk.WhyNot;
        Log.Instance.Debug(FormattableString.Invariant($"A press to talk in {Place} ended after {talk.Press.Length.TotalSeconds:0.0} s{(reason == null ? "" : " and was not listened to")}"));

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

        lock (talk.Press)
        {
            if (!talk.Press.IsWorthHearing)
            {
                return;
            }

            sound = talk.Press.Sound();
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
            Log.Instance.Warning($"A press to talk of user {talk.UserId} in {Place} was not written down: {e.GetType().Name}");
            _problem.SetFor(client, "The intercom crackled. Say it again, or type it.");
            return;
        }

        // Noise comes back as a note in brackets, such as "(coughs)"
        var words = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim();

        if (!words.Any(char.IsLetterOrDigit))
        {
            // The press is counted, and the person learns that nothing came of it
            _problem.SetFor(client, "The intercom heard nothing. Hold the button while you talk.");
            return;
        }

        await HearAsync(client, talk.UserId, words);
    }

    private async Task TypeAsync(string words)
    {
        if (words.Trim() is { Length: > 0 } said)
        {
            await HearAsync(ReactiveScope.ClientId, ReactiveScope.UserId, said);
        }
    }

    /// <summary>Somebody has said or typed something to the voice. Its answer is checked before anybody hears it, and a hint is never the model's own.</summary>
    private async Task HearAsync(int client, string userId, string said)
    {
        if (!_seats.TryGetValue(client, out var table))
        {
            return;
        }

        said = (said.Length > LongestSaid ? said[..LongestSaid] : said).Replace('«', '"').Replace('»', '"');

        if (!_words.Take(userId, DateTimeOffset.UtcNow))
        {
            _problem.SetFor(client, "The voice can't keep up. Give it a moment.");
            return;
        }

        string facts;
        IReadOnlyList<string> secrets;
        Moment asked;
        var people = People(table);

        lock (table.Gate)
        {
            if (table.Game is not { Phase: Phase.Play } game)
            {
                _problem.SetFor(client, "The intercom is dead until the lights go out.");
                return;
            }

            // One answer at a time: the voice has one mouth
            if (table.IsAnswering)
            {
                _problem.SetFor(client, "The voice is answering somebody else. Say it again in a moment.");
                return;
            }

            table.IsAnswering = true;
            // The voice answers aloud to everybody, so its model knows only the clues that the person who asks holds
            var mine = game.Deal(people).TryGetValue(userId, out var hand) ? hand : game.Told;
            (facts, secrets, asked) = (Intercom.Facts(game, mine), Intercom.Secrets(game), MomentOf(table)!);
        }

        try
        {
            var clock = Stopwatch.StartNew();
            var reply = await ThinkAsync(client, userId, $"{facts}\nOne of them says to you: «{said}»");
            var say = reply?.Say.Trim() ?? "";
            var fault = say.Length == 0 ? "nothing came" : clock.Elapsed >= LongestThought ? "too late" : !Intercom.MayBeSaid(say, secrets) ? "against the rules for its lines" : await WhyNotCheckedInTimeAsync(say, LongestThought - clock.Elapsed);

            lock (table.Gate)
            {
                // The game may have ended, begun again or moved to another lock while the model thought, and the person may have left
                if (!asked.IsAtLockOf(MomentOf(table)) || !_seats.ContainsKey(client))
                {
                    Log.Instance.Debug($"An answer of the voice in {Place} came after the game had moved on, and was dropped");

                    if (_seats.ContainsKey(client))
                    {
                        _problem.SetFor(client, "The room moved on while the voice thought. Say it again.");
                    }

                    return;
                }
            }

            Log.Instance.Debug($"The voice answered in {Place} after {clock.ElapsedMilliseconds} ms with {(fault == null ? "its own words" : $"a ready line ({fault})")}");

            if (reply is { WantsHint: true })
            {
                GiveHint(table, userId, fault == null ? say : null, asked);
            }
            else
            {
                Say(table, fault == null ? say : Intercom.Say(Cue.Brushoff, Random.Shared), payer: fault == null ? userId : null);
            }
        }
        finally
        {
            lock (table.Gate)
            {
                if (table.Number == asked.Number)
                {
                    table.IsAnswering = false;
                }
            }
        }
    }

    /// <summary>The safety check of a line, within what is left of the time an answer may take.</summary>
    /// <returns>Why the line is not said, or null when it passed in time.</returns>
    private async Task<string?> WhyNotCheckedInTimeAsync(string line, TimeSpan left)
    {
        try
        {
            return await IsFriendlyAsync(line).WaitAsync(left) ? null : "not passed by the safety check";
        }
        catch (TimeoutException)
        {
            // The voice says a ready line, and the check's answer is not waited for
            return "too late";
        }
    }

    /// <returns>What the model makes of it, or null when it fails, takes too long or has thought enough for today. The game goes on without it.</returns>
    private async Task<Script.Reply?> ThinkAsync(int client, string userId, string about)
    {
        if (await WhyNotAsync(userId, Costly.Thought) is { } reason)
        {
            // The voice answers with a ready line, and the person who asked learns why
            if (app.Clients[client] != null)
            {
                _problem.SetFor(client, reason);
            }

            return null;
        }

        try
        {
            async Task<Script.Reply> Think() => await Emerge.Run<Script.Reply>(Mind, pass =>
            {
                pass.SystemPrompt = Script.Voice;
                pass.Command = about;
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = LongestThought;
                pass.Regions = EyeRegions;
            });

            // The model's own limit does not count the time it takes to connect
            return await Think().WaitAsync(LongestThought);
        }
        catch (Exception e)
        {
            // The voice has a ready line for this
            Log.Instance.Warning($"No answer of the voice in {Place}: {e.GetType().Name}");
            return null;
        }
    }
}
