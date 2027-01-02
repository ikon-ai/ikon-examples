/// <summary>The microphones: each person is heard in the language they chose, and their own words show on their own page while they talk.</summary>
public partial class ParleyApp
{
    // Deepgram keeps no sound and no words, and trains on nothing. Many other live recognizers keep or train on what they hear. 'ikon model show <model>' says what a model's provider does
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.DeepgramNova3General;
    private static readonly TimeSpan EndOfTurn = TimeSpan.FromMilliseconds(900);

    // The recognizer sometimes sends the final words before the pause is over, and then sends nothing at the end of the pause.
    // This limit ends the turn anyway. 1000 ms is the shortest limit that the recognizer accepts
    private static readonly TimeSpan LongestPause = TimeSpan.FromMilliseconds(1000);

    // The end of a voice still sounds in the room just after it has played, and the microphone picks it up
    private static readonly TimeSpan EchoTail = TimeSpan.FromMilliseconds(500);

    // Listening breaks off now and then on a long evening, so only breaks in a row are shown to the person
    private const int FailuresToShow = 3;
    private static readonly TimeSpan SteadyListening = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan BeforeListeningAgain = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan LongestBeforeListeningAgain = TimeSpan.FromSeconds(20);

    // The recognizer sends no end of turn after noise that it first took for a word
    private static readonly TimeSpan WordsFade = TimeSpan.FromSeconds(4);

    // Listening costs by the second, so a microphone that hears no words for this long is turned off
    private static readonly TimeSpan QuietToSleep = TimeSpan.FromMinutes(5);

    // How much sound is counted at a time against the day's limit, before it is sent
    private const int SecondsCounted = 10;

    // Enough for speech, and a third of the data a browser sends
    private const int HeardRate = 16000;

    private sealed class Microphone(int clientSessionId, string streamId, string userId, int rate, int channels)
    {
        public int ClientSessionId => clientSessionId;
        public string StreamId => streamId;
        public string UserId => userId;
        public int Rate => rate;
        public int Channels => channels;
        public Channel<float[]> Sound { get; } = Channel.CreateBounded<float[]>(new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest });

        /// <summary>The frames that are paid for and not sent yet.</summary>
        public long Paid { get; set; }

        public long WordsAt { get; set; } = Environment.TickCount64;
    }

    private readonly ConcurrentDictionary<(int Client, string Stream), Microphone> _microphones = new();

    /// <summary>The format of each stream of sound that a page has begun.</summary>
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();

    // The captures that the app turned off, until their page starts a new one
    private readonly ConcurrentDictionary<(int Client, string Stream), bool> _stopped = new();

    // How many times the app has turned each page's microphone off
    private readonly ClientReactive<int> _micTurn = new(0);

    // Until when a page hears a voice, so that its microphone does not write down what the table says
    private readonly ConcurrentDictionary<int, long> _pausedUntil = new();

    // Counts what each person's plate has shown, so that only the newest words fade
    private readonly ConcurrentDictionary<string, int> _shown = new();

    private void PauseMicrophones(int[] clients, TimeSpan time)
    {
        foreach (var client in clients)
        {
            _pausedUntil[client] = Environment.TickCount64 + (long)time.TotalMilliseconds;
        }
    }

    private void ListenToMicrophones()
    {
        Audio.AudioInputStreamBeginAsync += async args => _formats[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);

        Audio.AudioInputFrameAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);

            // A page begins its stream only once. When it starts a later capture on the same stream, IsFirst on the first frame is the only sign of it
            if (args.IsFirst)
            {
                _stopped.TryRemove(key, out _);

                if (_microphones.TryRemove(key, out var before))
                {
                    before.Sound.Writer.TryComplete();
                }
            }

            if ((_microphones.GetValueOrDefault(key) ?? Open(key, args.ClientContext.UserId)) is not { } microphone)
            {
                return;
            }


            if (Environment.TickCount64 - microphone.WordsAt > QuietToSleep.TotalMilliseconds)
            {
                Close(microphone, "micSlept");
                return;
            }

            microphone.Paid -= args.Samples.Length / microphone.Channels;

            if (microphone.Paid < 0)
            {
                // Added before the count has answered, so the frames that come meanwhile don't count the same seconds again
                microphone.Paid += (long)microphone.Rate * SecondsCounted;

                if (await WhyNotTakeAsync(microphone.UserId, Costly.Seconds, SecondsCounted) is { } why)
                {
                    Close(microphone, why);
                    return;
                }
            }

            var isPaused = _pausedUntil.TryGetValue(args.ClientSessionId, out var until) && Environment.TickCount64 < until;

            // Sends silence instead of skipping the frame, because the recognizer needs it to notice that a turn has ended
            microphone.Sound.Writer.TryWrite(ForRecognizer(args.Samples, microphone, isPaused));
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            _formats.TryRemove((args.ClientSessionId, args.StreamId), out _);
            _stopped.TryRemove((args.ClientSessionId, args.StreamId), out _);

            if (_microphones.TryRemove((args.ClientSessionId, args.StreamId), out var microphone))
            {
                microphone.Sound.Writer.TryComplete();
            }
        };
    }

    /// <summary>Begins to listen to a stream of sound, when its person sits at the table and the app has not stopped the capture.</summary>
    private Microphone? Open((int Client, string Stream) key, string userId)
    {
        if (_stopped.ContainsKey(key) || !_formats.TryGetValue(key, out var format) || _table.Value.Find(userId) == null)
        {
            return null;
        }

        var microphone = new Microphone(key.Client, key.Stream, userId, format.Rate, format.Channels);

        if (!_microphones.TryAdd(key, microphone))
        {
            return _microphones.GetValueOrDefault(key);
        }

        HearAsync(microphone).ObserveInBackground(Unobserved);
        return microphone;
    }

    /// <summary>Stops listening to a microphone and turns it off on its page.</summary>
    /// <param name="why">The key of the words that tell the person why, or null when they know.</param>
    private void Close(Microphone microphone, string? why)
    {
        var key = (microphone.ClientSessionId, microphone.StreamId);

        // The page sends sound for a moment more, which must not open the microphone again
        _stopped[key] = true;

        if (!_microphones.TryRemove(KeyValuePair.Create(key, microphone)))
        {
            return;
        }

        microphone.Sound.Writer.TryComplete();
        _isMicOn.SetFor(microphone.ClientSessionId, false);

        if (why != null)
        {
            _problem.SetFor(microphone.ClientSessionId, why);
        }

        // A capture button captures for as long as it is drawn, so the page gets a new one in its place
        _micTurn.SetFor(microphone.ClientSessionId, _micTurn.ValueFor(microphone.ClientSessionId) + 1);
    }

    private static float[] ForRecognizer(ReadOnlySpan<float> samples, Microphone microphone, bool isPaused)
    {
        var sound = new float[AudioResampler.CalculateResampledFrameCount(samples.Length / microphone.Channels, microphone.Rate, HeardRate)];

        if (!isPaused)
        {
            AudioResampler.Resample(samples, sound, microphone.Rate, HeardRate, microphone.Channels, 1);
        }

        return sound;
    }

    private async Task HearAsync(Microphone microphone)
    {
        var failures = 0;

        try
        {
            while (!microphone.Sound.Reader.Completion.IsCompleted)
            {
                if (_table.Value.Find(microphone.UserId) is not { } seat)
                {
                    return;
                }

                var said = new StringBuilder();
                var listening = Stopwatch.StartNew();

                try
                {
                    using var recognizer = new SpeechRecognizer(Ears);
                    var config = new RecognizeContinuousSpeechConfig
                    {
                        Language = Languages.ForEars(seat.Language),
                        SampleRate = HeardRate,
                        ChannelCount = 1,
                        InterimResults = true,
                        TurnDetection = SpeechTurnDetection.Silence,
                        EndOfTurnSilence = EndOfTurn,
                        MaxTurnSilence = LongestPause,
                    };

                    await foreach (var heard in recognizer.RecognizeContinuousSpeechAsync(config, microphone.Sound.Reader.ReadAllAsync()))
                    {
                        if (failures >= FailuresToShow)
                        {
                            _problem.SetFor(microphone.ClientSessionId, null);
                        }

                        failures = 0;

                        if (!string.IsNullOrWhiteSpace(heard.Text))
                        {
                            microphone.WordsAt = Environment.TickCount64;
                        }

                        if (heard.IsFinal)
                        {
                            said.Append(heard.Text.Trim()).Append(' ');
                        }

                        if (heard.IsEndOfTurn)
                        {
                            Finish(seat.Id, said);
                        }
                        else
                        {
                            SaysNow(seat.Id, said + (heard.IsFinal ? "" : heard.Text));
                        }
                    }
                }
                catch (Exception e)
                {
                    failures = listening.Elapsed > SteadyListening ? 1 : failures + 1;
                    Log.Instance.Warning($"Listening to user {microphone.UserId} at table {Tag} broke off ({failures}): {e.GetType().Name}");

                    if (failures == FailuresToShow)
                    {
                        _problem.SetFor(microphone.ClientSessionId, "failed");
                    }
                }

                Finish(seat.Id, said);
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(BeforeListeningAgain.TotalSeconds * Math.Pow(2, failures), LongestBeforeListeningAgain.TotalSeconds)));
            }
        }
        finally
        {
            // Nothing is sent or counted for a person who has left the table
            _microphones.TryRemove(KeyValuePair.Create((microphone.ClientSessionId, microphone.StreamId), microphone));
        }
    }

    private void Finish(string seatId, StringBuilder said)
    {
        var text = said.ToString();
        said.Clear();
        SaysNow(seatId, null);

        // Noise comes back as punctuation or as a note in brackets, such as "(coughs)"
        if (Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim() is { } words && words.Any(char.IsLetterOrDigit))
        {
            SpeakAsync(seatId, words, seatId).ObserveInBackground(e => Log.Instance.Warning($"Something heard at table {Tag} was not added: {e.GetType().Name}"));
        }
    }

    /// <param name="words">What the person has said so far, or null when they have stopped.</param>
    private void SaysNow(string seatId, string? words)
    {
        lock (_gate)
        {
            var live = _live.Value;
            _live.Value = string.IsNullOrWhiteSpace(words) || _table.Value.Find(seatId) == null ? live.Remove(seatId) : live.SetItem(seatId, words.Trim());
        }

        var shown = _shown.AddOrUpdate(seatId, 1, (_, n) => n + 1);

        if (!string.IsNullOrWhiteSpace(words))
        {
            FadeAsync(seatId, shown).ObserveInBackground(Unobserved);
        }
    }

    private async Task FadeAsync(string seatId, int shown)
    {
        await Task.Delay(WordsFade);

        if (_shown.TryGetValue(seatId, out var latest) && latest == shown)
        {
            SaysNow(seatId, null);
        }
    }
}
