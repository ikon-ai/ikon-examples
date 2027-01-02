/// <summary>
/// The open microphone. The app finds each stretch of speech in it itself (Rules/Ear.cs): a stretch is counted in the database when it begins and is cut off at its longest.
/// When the count has allowed it, the stretch goes to the recognizer: at up to three pauses the part so far, and when it has ended the whole, unless nothing was said after the last pause.
/// No sound is kept after that.
/// </summary>
public partial class DryRunApp
{
    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(12);

    /// <summary>One page's microphone.</summary>
    private sealed class Listening(Ear ear)
    {
        public Ear Ear => ear;

        // Of the stretch that is open: the rehearsal it began in, where the clock stood, whether it cut the other side off, and whether the day's count allows it
        public int Number { get; set; }

        public int StartMs { get; set; }

        public bool CutThemOff { get; set; }

        public Task<string?> WhyNot { get; set; } = Task.FromResult<string?>(null);

        // What a recognizer made of the stretch at its pauses, and which of those answers may stand for the whole
        public Guessing<Task<string?>> Guesses { get; } = new();

        // The stretch has enough voice to be speech: the other side has stopped for it, and the answer to it is counted
        public bool IsSpeech { get; set; }

        // The counts for the answer to this stretch, taken when it has enough voice so that the answer does not wait for them. A cough or a knock uses none
        public Paid? Paid { get; set; }
    }

    /// <summary>The day's counts for one answer of the other side, asked for ahead of it: one thing a model writes, and one line made into sound.</summary>
    private sealed record Paid(Task<string?> Thought, Task<string?> Line);

    private Paid Pay(string userId) => new(WhyNotAsync(userId, Costly.Thought), WhyNotAsync(userId, Costly.Line));

    /// <summary>A stretch of speech that has ended.</summary>
    /// <param name="Seconds">How long it was.</param>
    /// <param name="SinceVoice">How much silence it ends with.</param>
    /// <param name="WasCutIn">The other side broke into it.</param>
    private sealed record Stretch(string UserId, int Number, float[] Sound, int Rate, int Channels, double Seconds, double SinceVoice, bool IsCutOff, bool IsWorthHearing, bool WasCutIn, bool CutThemOff, int StartMs, Task<string?> WhyNot, long EndedAt, Paid? Paid, Task<string?>? Guess);

    // A page opens its microphone once and sends its sound on one stream, so the sound's format is kept from the stream's beginning
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), Listening> _ears = new();

    // Every stretch asks the database, so there is a limit that nobody who has something to say will reach
    private readonly Allowance _stretching = new(most: 24, TimeSpan.FromSeconds(60));

    // Stretches are written down one after the other, so that their words join in the order they were said
    private readonly SemaphoreSlim _hearing = new(1, 1);

    private void ListenToThePerson()
    {
        Audio.AudioInputStreamBeginAsync += async args => _formats[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);

        Audio.AudioInputFrameAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);

            if (!_ears.TryGetValue(key, out var listening))
            {
                if (!_formats.TryGetValue(key, out var format))
                {
                    return;
                }

                listening = _ears.GetOrAdd(key, _ => new Listening(new Ear(format.Rate, format.Channels, DailyLimit.LongestStretch)));
            }

            Hear(key.ClientSessionId, listening, args.Samples, args.ClientContext.UserId, args.IsFirst, args.IsLast);
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);
            _formats.TryRemove(key, out _);
            DropEar(key);
        };
    }

    /// <summary>Takes what a microphone sent, and acts when a stretch of speech begins or ends in it.</summary>
    /// <param name="isFirst">The microphone was just turned on, so nothing from before belongs to what it sends now.</param>
    /// <param name="isLast">The microphone was turned off, so what is open ends here.</param>
    private void Hear(int client, Listening listening, ReadOnlySpan<float> samples, string userId, bool isFirst, bool isLast)
    {
        bool isHeard;
        bool isOverVoice;
        bool mayBreakIn;
        Mind mind;
        double before;
        int current;

        lock (_gate)
        {
            // A rehearsal that is ending takes what is being said to its end itself (FinishEars)
            if (_isEnding)
            {
                return;
            }

            current = _number;
            // Nothing is listened to outside a rehearsal, or while the other side has just broken in
            isHeard = Now == Stage.Live && !_isDeaf;

            // The echo of a line is still in the room for a moment after its last word
            isOverVoice = _speech != null || _quietAt != 0 && Stopwatch.GetElapsedTime(_quietAt) < AfterVoice;

            // For breaking into a long speech: the mind as it was before the line that is being said, and how long that line already is
            (mind, before) = IsJoinable && _take.Moments.Count > 0 ? (_take.Moments[^1].Mind, _take.Lines[^1].Seconds) : (_take.Mind, 0.0);
            mayBreakIn = _take.BreakIns < Counterpart.MostCutIns;
        }

        bool isStale;

        lock (listening)
        {
            // A stretch that was left open when its rehearsal ended is not part of the next one
            isStale = listening.Ear.IsOpen && listening.Number != current;
        }

        if (!isHeard || isFirst || isStale)
        {
            bool wasOpen;
            int number;

            lock (listening)
            {
                wasOpen = listening.Ear.End();
                number = listening.Number;
                listening.Ear.Reset();
            }

            if (wasOpen)
            {
                lock (_gate)
                {
                    if (_number == number)
                    {
                        _open = Math.Max(0, _open - 1);
                        Draw();
                    }
                }
            }

            if (!isHeard)
            {
                return;
            }
        }

        Noticed noticed;
        Stretch? stretch = null;

        lock (listening)
        {
            var ear = listening.Ear;
            noticed = ear.Add(samples, isOverVoice);
            var wasCutIn = false;

            if (noticed == Noticed.Began)
            {
                if (isLast)
                {
                    // The microphone was turned off in the moment somebody began: there is nothing to hear
                    ear.End();
                    ear.Reset();
                    return;
                }

                Begin(listening, userId);
            }

            if (ear.IsOpen && !listening.IsSpeech && ear.IsWorthHearing)
            {
                Speak(listening, userId);
            }

            // Steady noise is no speech that goes on for too long: most of the stretch has to be voice
            if (noticed is Noticed.Nothing or Noticed.Paused && ear.IsOpen && mayBreakIn && ear.IsMostlyVoice && Counterpart.MayCutIn(mind, before + ear.Seconds))
            {
                ear.End();
                (noticed, wasCutIn) = (Noticed.Ended, true);
            }
            else if (isLast && ear.End())
            {
                // Whatever else was noticed in the last sound, a microphone that is turned off ends what was being said
                noticed = Noticed.Ended;
            }

            if (noticed == Noticed.Paused && listening.Guesses.MayAsk)
            {
                // They may be done. A recognizer starts on what was said so far, so that the answer does not wait for it if they are
                listening.Guesses.Keep(GuessAsync(listening.WhyNot, ear.Peek(), ear.Rate, ear.Channels), ear.VoiceUntil);
            }

            if (noticed == Noticed.Ended)
            {
                // An early answer stands for the whole stretch only when nothing was said after it. Otherwise all of the stretch is written down again
                var guess = wasCutIn ? null : listening.Guesses.Use(ear.VoiceUntil);
                stretch = new Stretch(userId, listening.Number, ear.Take(), ear.Rate, ear.Channels, ear.Seconds, wasCutIn ? 0 : ear.SinceVoice, ear.IsCutOff, ear.IsWorthHearing, wasCutIn, listening.CutThemOff, listening.StartMs, listening.WhyNot,
                    Stopwatch.GetTimestamp() - (long)((wasCutIn ? 0 : ear.SinceVoice) * Stopwatch.Frequency), listening.Paid, guess);
            }
        }

        if (stretch != null)
        {
            Ended(client, stretch);
        }
    }

    // For this long after the other side's last word, only loud sound starts a stretch
    private static readonly TimeSpan AfterVoice = TimeSpan.FromSeconds(0.5);

    /// <summary>A stretch has ended: the other side breaks in if that is what ended it, and the stretch is written down.</summary>
    private void Ended(int client, Stretch stretch)
    {
        lock (_gate)
        {
            if (_number == stretch.Number)
            {
                _writing++;

                if (stretch.WasCutIn && Now == Stage.Live)
                {
                    BreakIn();
                }
            }
        }

        HearStretchAsync(client, stretch).ObserveInBackground();
    }

    /// <summary>Sound began that may be speech. The stretch is counted, and the other side does not start a line while it is open. It is not yet stopped: a knock is no interruption.</summary>
    private void Begin(Listening listening, string userId)
    {
        var isAllowed = _stretching.Take(userId, DateTimeOffset.UtcNow);
        var whyNot = isAllowed ? WhyNotAsync(userId, Costly.Stretch) : Task.FromResult<string?>("You're speaking in very short bursts. Wait a moment, then go on.");

        lock (_gate)
        {
            _open++;
            _measured.Stretches++;
            listening.Number = _number;
            listening.StartMs = Math.Max(0, ClockMs - (int)(listening.Ear.Seconds * 1000));
            listening.CutThemOff = false;
            listening.WhyNot = whyNot;
            listening.Paid = null;
            listening.IsSpeech = false;
            listening.Guesses.Reset();
            Draw(v => v with { Notice = null });
        }
    }

    /// <summary>
    /// The stretch has enough voice to be somebody speaking: whoever was speaking stops, an answer that was being written is dropped,
    /// and the model's writing and the voiced line that will answer it are counted.
    /// </summary>
    private void Speak(Listening listening, string userId)
    {
        listening.IsSpeech = true;
        var paid = listening.WhyNot is { IsCompletedSuccessfully: true, Result: not null } ? null : Pay(userId);

        lock (_gate)
        {
            if (_number != listening.Number)
            {
                return;
            }

            listening.CutThemOff = Interrupt();
            listening.Paid = paid;
            _reply?.Cancel();
            Draw();
        }
    }

    /// <summary>The rehearsal is ending: what somebody is saying now ends here and is written down like any other stretch.</summary>
    private void FinishEars(int number)
    {
        foreach (var (key, listening) in _ears)
        {
            Stretch? stretch = null;

            lock (listening)
            {
                var ear = listening.Ear;

                if (listening.Number == number && ear.End())
                {
                    stretch = new Stretch(app.Clients[key.Client]?.UserId ?? UserId, number, ear.Take(), ear.Rate, ear.Channels, ear.Seconds, ear.SinceVoice, ear.IsCutOff, ear.IsWorthHearing, false, listening.CutThemOff, listening.StartMs, listening.WhyNot,
                        Stopwatch.GetTimestamp(), null, listening.Guesses.Use(ear.VoiceUntil));
                    ear.Reset();
                }
            }

            if (stretch != null)
            {
                Ended(key.Client, stretch);
            }
        }
    }

    private static async Task<string> RecognizeAsync(float[] samples, int sampleRate, int channels)
    {
        // One channel at the recognizer's own rate: the rest of what a microphone sends only takes longer to get there
        var (sound, rate) = Speech.ForRecognizer(samples, sampleRate, channels);
        using var recognizer = new SpeechRecognizer(Recognizer);
        return (await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Samples = sound, SampleRate = rate, ChannelCount = 1, Language = "en" }).WaitAsync(LongestListening)).Text ?? "";
    }

    /// <summary>What the recognizer makes of a stretch that may not be over, or null when the day's count does not allow it or the recognizer fails. The stretch is then written down when it has ended, or not at all.</summary>
    private static async Task<string?> GuessAsync(Task<string?> whyNot, float[] samples, int sampleRate, int channels)
    {
        try
        {
            return await whyNot == null ? await RecognizeAsync(samples, sampleRate, channels) : null;
        }
        catch (Exception)
        {
            // It is tried once more when the stretch has ended, and that failure is the one the person is told about
            return null;
        }
    }

    /// <summary>A page has left or closed its microphone: what it was saying is forgotten.</summary>
    private void DropEar((int Client, string Stream) key)
    {
        if (!_ears.TryRemove(key, out var listening))
        {
            return;
        }

        bool wasOpen;

        lock (listening)
        {
            wasOpen = listening.Ear.End();
            listening.Ear.Reset();
        }

        if (wasOpen)
        {
            lock (_gate)
            {
                _open = Math.Max(0, _open - 1);
                Draw();
            }
        }
    }

    private void DropEars(int client)
    {
        foreach (var key in _ears.Keys.Where(k => k.Client == client).ToList())
        {
            DropEar(key);
        }

        foreach (var key in _formats.Keys.Where(k => k.Client == client).ToList())
        {
            _formats.TryRemove(key, out _);
        }
    }

    /// <summary>A stretch has ended: when the day's count allows it, a recognizer writes it down, the rules hear it, and the other side answers.</summary>
    private async Task HearStretchAsync(int client, Stretch stretch)
    {
        // Whether the stretch put words on the record. Without words, whatever it stopped goes on
        var hasWords = false;

        try
        {
            await _hearing.WaitAsync(app.StoppingToken);

            try
            {
                var reason = await stretch.WhyNot;
                Log.Instance.Debug($"A stretch of speech of user {stretch.UserId} ended after {Seconds(stretch.Seconds)} s{(reason == null ? "" : " and was not listened to")}");

                // The page may have been closed in the meantime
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

                if (!stretch.IsWorthHearing)
                {
                    return;
                }

                string theirLine;

                lock (_gate)
                {
                    // A rehearsal that ended while they spoke gets no more words, and no recognizer is paid for them
                    if (_number != stretch.Number || Now != Stage.Live)
                    {
                        return;
                    }

                    theirLine = _take.TheirLast;
                }

                string text;
                var clock = Stopwatch.StartNew();

                try
                {
                    text = (stretch.Guess == null ? null : await stretch.Guess) ?? await RecognizeAsync(stretch.Sound, stretch.Rate, stretch.Channels);
                }
                catch (Exception e)
                {
                    // The person can say it again or type it. The stretch stays counted, so nobody can go on without a limit while the recognizer fails
                    Log.Instance.Warning($"A stretch of speech of user {stretch.UserId} was not written down: {e.GetType().Name}");
                    _problem.SetFor(client, "Your last words weren't caught. Say them again, or type them.");
                    return;
                }

                // Noise comes back as a note in brackets, such as "(coughs)"
                var words = Lines.Bare(Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", ""));

                if (!words.Any(char.IsLetterOrDigit))
                {
                    return;
                }

                // A loudspeaker gives the other side's own words back to the microphone. They are not the person's, and they put no number on the table
                if (stretch.CutThemOff && Words.IsEcho(words, theirLine))
                {
                    Log.Instance.Debug($"A stretch of speech of user {stretch.UserId} was the other side's own voice and was dropped");
                    return;
                }

                lock (_gate)
                {
                    if (_number != stretch.Number || Now != Stage.Live)
                    {
                        return;
                    }

                    var endMs = stretch.StartMs + (int)((stretch.Seconds - stretch.SinceVoice) * 1000);
                    var said = new Said(Who.You, stretch.StartMs, endMs, words, SpokenMs: Math.Max(1, endMs - stretch.StartMs));

                    // The line that broke into this stretch is on the record already, so what was said goes before it
                    _take = stretch.CutThemOff ? _take.Reopened() : _take;
                    _take = stretch.WasCutIn ? _take.BrokenInto(_scene, said, stretch.CutThemOff) : IsJoinable ? _take.YouGoOn(_scene, words, stretch.StartMs, endMs) : _take.YouSay(_scene, said, stretch.CutThemOff);
                    _heardAt = stretch.EndedAt;
                    _measured.HearMs.Add((int)clock.ElapsedMilliseconds);
                    hasWords = true;
                    Draw();
                }
            }
            finally
            {
                _hearing.Release();
            }
        }
        finally
        {
            bool isAnswered;
            bool isResumed;

            lock (_gate)
            {
                if (_number == stretch.Number)
                {
                    _open = Math.Max(0, _open - 1);
                    _writing = Math.Max(0, _writing - 1);
                }

                var isHere = _number == stretch.Number && Now == Stage.Live && _open == 0;
                isAnswered = !stretch.WasCutIn && isHere && _take.Lines.Count > 0 && _take.Lines[^1].Who == Who.You;

                // What stopped the other side had no words, so it was no interruption, and the line is said again
                isResumed = !hasWords && !stretch.WasCutIn && stretch.CutThemOff && isHere;
                Draw();
            }

            if (stretch.WasCutIn)
            {
                // The line that broke in is the answer. The microphone is heard again when it has been said
                AfterBreakInAsync(stretch.Number).ObserveInBackground();
            }
            else if (isAnswered)
            {
                AnswerAsync(stretch.Number, stretch.Paid).ObserveInBackground();
            }
            else if (isResumed)
            {
                SayAgainAsync(stretch.Number).ObserveInBackground();
            }
        }
    }
}
