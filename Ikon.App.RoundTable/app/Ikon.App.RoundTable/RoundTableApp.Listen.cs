/// <summary>
/// The microphone. The app collects each press itself: a press is counted in the database when it begins, is cut off at its longest,
/// and goes to the recognizer only after the button is let go and the count has allowed it.
/// </summary>
public partial class RoundTableApp
{
    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    // What is held longer is cut off here, so one press never costs more than this much listening
    private static readonly TimeSpan LongestPress = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(12);

    /// <summary>A press of the button to talk that is held down now.</summary>
    /// <param name="WhyNot">Why nobody listens to it, or null. The day's count is asked when the press begins, and is known by the time it ends.</param>
    /// <param name="Began">What was on the table when the button went down.</param>
    private sealed record Held(string UserId, Press Press, Task<string?> WhyNot, Moment Began);

    // A page opens its microphone once and then sends one press after another on it, so the sound's format is kept between presses
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), Held> _presses = new();

    // Every press asks the database, so there is a limit that nobody who has something to say will reach
    private readonly Allowance _pressing = new(most: 12, TimeSpan.FromSeconds(30));

    // While somebody holds the button or their words are being written down, the table waits. It is read and written with the gate held
    private readonly Floor _floor = new();

    private void ListenToThePerson()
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
        if (_presses.TryRemove(key, out _))
        {
            StopListening();
        }

        if (app.Clients[key.Client] == null || !_formats.TryGetValue(key, out var format))
        {
            return;
        }

        var whyNot = _pressing.Take(userId, DateTimeOffset.UtcNow) ? WhyNotAsync(userId, Costly.Talk) : Task.FromResult<string?>("Give the table a moment.");

        lock (_gate)
        {
            _presses[key] = new Held(userId, new Press(format.Rate, format.Channels, LongestPress), whyNot, new Moment(_number, Now is Stage.Reading or Stage.Debate));

            // Whoever speaks stops at once, and the table turns to the person
            _floor.Take();

            if (_saying > 0)
            {
                _debate?.Cut(_saying);
            }

            Interrupt();
            Show(v => v with { IsListening = true, IsSpeaking = false, Record = _debate is { } debate ? LinesOf(debate) : v.Record });
        }
    }

    /// <summary>One press less is being listened to. When none is left, the table goes on.</summary>
    private void StopListening()
    {
        lock (_gate)
        {
            if (_floor.Give())
            {
                Show(v => v with { IsListening = false });
            }
        }
    }

    private async Task WaitForThePersonAsync(CancellationToken stop)
    {
        Task? waiting;

        lock (_gate)
        {
            waiting = _floor.Free;
        }

        if (waiting == null)
        {
            return;
        }

        try
        {
            await waiting.WaitAsync(LongestWait, stop);
        }
        catch (TimeoutException)
        {
            // A press that never ended, such as a page that lost its button while it was held. The table goes on without it
            Log.Instance.Warning($"The table of user {UserId} stopped waiting for a press of the microphone");

            lock (_gate)
            {
                _floor.GiveUp();
                Show(v => v with { IsListening = false });
            }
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
            ListenAsync(key.Client, talk).ObserveInBackground();
        }
        else
        {
            StopListening();
        }
    }

    /// <summary>A page has left: what it held is forgotten, and its sound goes nowhere.</summary>
    private void DropPresses(int client)
    {
        foreach (var key in _presses.Keys.Where(k => k.Client == client).ToList())
        {
            if (_presses.TryRemove(key, out _))
            {
                StopListening();
            }
        }

        foreach (var key in _formats.Keys.Where(k => k.Client == client).ToList())
        {
            _formats.TryRemove(key, out _);
        }
    }

    /// <summary>Somebody has let go of the button: when the day's count allows it, what they said is written down and the table hears it.</summary>
    private async Task ListenAsync(int client, Held talk)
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

            string text;

            try
            {
                using var recognizer = new SpeechRecognizer(Recognizer);
                text = (await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Samples = sound, SampleRate = talk.Press.Rate, ChannelCount = talk.Press.Channels, Language = "en" }).WaitAsync(LongestListening)).Text ?? "";
            }
            catch (Exception e)
            {
                // The person can say it again or type it. Their press stays counted, so nobody can go on pressing without a limit while the recognizer fails
                Log.Instance.Warning($"A press of the microphone of user {talk.UserId} was not written down: {e.GetType().Name}");
                _problem.SetFor(client, "The table didn't catch that. Say it again, or type it.");
                return;
            }

            // Noise comes back as a note in brackets, such as "(coughs)"
            var words = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim();

            if (isCutOff)
            {
                // What came after the longest press went nowhere, and the person is told. A refusal of what was heard replaces this
                _problem.SetFor(client, "The table hears twenty seconds at a time, so it missed the end of that.");
            }

            if (words.Any(char.IsLetterOrDigit))
            {
                Hear(talk.UserId, client, words, talk.Began);
            }
        }
        finally
        {
            StopListening();
        }
    }
}
