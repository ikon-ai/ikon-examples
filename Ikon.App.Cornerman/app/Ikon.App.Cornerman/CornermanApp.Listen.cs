/// <summary>The microphones. A command is found in the words while they are still being spoken, and the fighter hears it at once.</summary>
public partial class CornermanApp
{
    // Its provider keeps no sound and no words and trains on nothing, which many live recognizers do. Never put one here that trains on voices or keeps them. 'ikon model show' says what a model does
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    // The recognizer decides on a word after this silence. It chops a longer sentence into pieces, and Listener puts together what belongs together
    private static readonly TimeSpan EndOfWord = TimeSpan.FromMilliseconds(10);

    private const int HeardRate = 16000;

    // The recognizer stays open between two shouts, because opening it takes longer than a shout
    private static readonly TimeSpan OpenWithoutPress = TimeSpan.FromSeconds(100);
    private static readonly TimeSpan SilentFrame = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan BeforeListeningAgain = TimeSpan.FromMilliseconds(300);
    private const int MostFailures = 5;

    // Milliseconds from the last sound until its words are here for certain
    private const int WordsOnTheWay = 2500;
    private const int FailuresToShow = 2;

    /// <summary>One coach's microphone.</summary>
    private sealed class Ear(int client, string userId, Listener listener)
    {
        public int Client { get; } = client;

        public string UserId { get; } = userId;

        public Listener Listener { get; } = listener;

        public Channel<float[]> Sound { get; } = Channel.CreateBounded<float[]>(new BoundedChannelOptions(400) { FullMode = BoundedChannelFullMode.DropOldest });

        public Loudness Loudness { get; } = new();

        public Pause Pause { get; } = new();

        /// <summary>The corner it speaks for.</summary>
        public int Who { get; set; }

        /// <summary>The button is held down, and sound comes in.</summary>
        public bool IsHeld { get; set; }

        /// <summary>A voice has begun, and nobody knows yet what it says.</summary>
        public bool IsUnclear { get; set; }

        public long FrameAt { get; set; }

        public long PressedAt { get; set; } = Environment.TickCount64;

        public (int Rate, int Channels) Format { get; set; }

        /// <summary>What has been said since the last pause. Locked, because two tasks use it.</summary>
        public StringBuilder Said { get; } = new();

        public long SaidAt { get; set; }
    }

    private readonly ConcurrentDictionary<int, Ear> _ears = new();

    /// <summary>What a coach's page has understood so far. Only that page shows it.</summary>
    private readonly ClientReactive<string> _hearing = new("");

    private void ListenToMicrophones()
    {
        Audio.AudioInputStreamBeginAsync += async args =>
        {
            if (OpenEar(args.ClientSessionId) is { } ear)
            {
                (ear.Format, ear.IsHeld, ear.PressedAt) = ((args.SampleRate, args.ChannelCount), true, Environment.TickCount64);
                Audio.SetSlotVolume(MediaTargets.To(ear.Client), "announcer", AnnouncerUnderVoice);
            }
        };

        Audio.AudioInputFrameAsync += async args =>
        {
            if (_ears.TryGetValue(args.ClientSessionId, out var ear) && ear.IsHeld)
            {
                Hear(ear, args.Samples);
            }
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            if (_ears.TryGetValue(args.ClientSessionId, out var ear))
            {
                (ear.IsHeld, ear.IsUnclear) = (false, false);
            }

            // Also when the ear has closed while the button was held
            Audio.SetSlotVolume(MediaTargets.To(args.ClientSessionId), "announcer", 1);
        };
    }

    /// <summary>The microphone of a coach, which begins to listen before the first word.</summary>
    private Ear? OpenEar(int client)
    {
        if (!_halls.TryGetValue(client, out var hall) || hall.CornerOf(client) is not { } corner)
        {
            return null;
        }

        if (_ears.TryGetValue(client, out var open))
        {
            return open;
        }

        var ear = new Ear(client, corner.UserId, new Listener(LexiconOf(corner.Language))) { Who = corner.Who };

        if (!_ears.TryAdd(client, ear))
        {
            return _ears.GetValueOrDefault(client);
        }

        ListenAsync(ear, corner.Language).ObserveInBackground();
        FillSilenceAsync(ear).ObserveInBackground();
        return ear;
    }

    private void CloseEar(int client)
    {
        if (_ears.TryRemove(client, out var ear))
        {
            ear.Sound.Writer.TryComplete();
        }
    }

    /// <summary>Closes this ear and not one that has been opened since.</summary>
    private void CloseEar(Ear ear)
    {
        _ears.TryRemove(KeyValuePair.Create(ear.Client, ear));
        ear.Sound.Writer.TryComplete();
    }

    private void Hear(Ear ear, float[] samples)
    {
        var (rate, channels) = ear.Format;
        var sound = new float[AudioResampler.CalculateResampledFrameCount(samples.Length / channels, rate, HeardRate)];
        AudioResampler.Resample(samples, sound, rate, HeardRate, channels, 1);
        ear.FrameAt = Environment.TickCount64;
        bool hasBegun, isVoiced;

        lock (ear.Loudness)
        {
            hasBegun = ear.Loudness.Hear(sound, sound.Length / (double)HeardRate);
            isVoiced = ear.Loudness.Quiet <= 0;
        }

        Pass(ear, sound, isVoiced);

        if (!hasBegun)
        {
            return;
        }

        // The ears prick up at the first sound, long before the word is understood
        ear.IsUnclear = true;

        if (_halls.TryGetValue(ear.Client, out var hall))
        {
            Send(hall, new BoutCue { Kind = (int)Said.Voice, Who = ear.Who, Words = "" });
        }
    }

    /// <summary>Gives sound to the recognizer. In a fight, silence is sent ahead so that each word is decided sooner. In the break it isn't, because people may pause between words.</summary>
    private void Pass(Ear ear, float[] sound, bool isVoiced)
    {
        if (!_halls.TryGetValue(ear.Client, out var hall) || !hall.With(b => b.Phase == Phase.Fight))
        {
            ear.Sound.Writer.TryWrite(sound);
            return;
        }

        // Two tasks come here: the microphone's and the one that fills in silence
        lock (ear.Pause)
        {
            var (isSent, silence) = ear.Pause.Next(isVoiced, sound.Length / (double)HeardRate);

            if (isSent)
            {
                ear.Sound.Writer.TryWrite(sound);
            }

            if (silence > 0)
            {
                ear.Sound.Writer.TryWrite(new float[(int)(HeardRate * silence)]);
            }
        }
    }

    /// <summary>Tells the bout who is in the middle of a word, so that the world can hold its breath.</summary>
    private void HearVoices(Hall hall)
    {
        foreach (var corner in hall.Corners)
        {
            var isSpeaking = corner.Client is { } client && _ears.TryGetValue(client, out var ear) && ear.Who == corner.Who && ear is { IsHeld: true, IsUnclear: true } && ear.Loudness.Quiet < 0.7;
            hall.With(b =>
            {
                b.Speaks(corner.Who, isSpeaking ? 1 : 0);
                return true;
            });
        }
    }

    /// <summary>The bell for the next round waits for a coach who is still talking, and for the words that are on their way.</summary>
    private void HoldBell(Hall hall)
    {
        foreach (var corner in hall.Corners)
        {
            if (corner.Client is not { } client || !_ears.TryGetValue(client, out var ear) || ear.Who != corner.Who)
            {
                continue;
            }

            if (ear.IsHeld || corner.IsThinking || Environment.TickCount64 - ear.FrameAt < WordsOnTheWay)
            {
                hall.With(b =>
                {
                    b.Extend(4);
                    return true;
                });
            }
        }
    }

    /// <summary>A recognizer notices the end of a word by the silence after it, so silence has to reach it when nobody holds the button.</summary>
    private async Task FillSilenceAsync(Ear ear)
    {
        using var timer = new PeriodicTimer(SilentFrame);
        var nextMinuteAt = Environment.TickCount64 + 60_000;

        while (_ears.GetValueOrDefault(ear.Client) == ear && await timer.WaitForNextTickAsync(app.StoppingToken))
        {
            var now = Environment.TickCount64;

            if (now - ear.FrameAt > SilentFrame.TotalMilliseconds * 1.5)
            {
                Pass(ear, new float[(int)(HeardRate * SilentFrame.TotalSeconds)], isVoiced: false);
            }

            EndAdvice(ear, now);

            if (now >= nextMinuteAt)
            {
                nextMinuteAt = now + 60_000;
                await MayListenAsync(ear);
            }

            if (!ear.IsHeld && now - ear.PressedAt > OpenWithoutPress.TotalMilliseconds)
            {
                CloseEar(ear);
            }
        }
    }

    /// <summary>Counts the next minute of listening. When there is none left today, the ear closes.</summary>
    private async Task MayListenAsync(Ear ear)
    {
        if (await WhyNotAsync(ear.UserId, Costly.Minute) is { } reason)
        {
            _problem.SetFor(ear.Client, reason);
            CloseEar(ear);
        }
    }

    private async Task ListenAsync(Ear ear, Language language)
    {
        // Counted while it already listens, so that the first shout doesn't wait for the database
        MayListenAsync(ear).ObserveInBackground();

        for (var failures = 0; failures < MostFailures && !ear.Sound.Reader.Completion.IsCompleted;)
        {
            try
            {
                using var recognizer = new SpeechRecognizer(Recognizer);
                var config = new RecognizeContinuousSpeechConfig
                {
                    Language = language.Code, SampleRate = HeardRate, ChannelCount = 1, InterimResults = true, TurnDetection = SpeechTurnDetection.Silence, EndOfTurnSilence = EndOfWord,
                };

                await foreach (var heard in recognizer.RecognizeContinuousSpeechAsync(config, ear.Sound.Reader.ReadAllAsync()))
                {
                    failures = 0;
                    Understand(ear, heard.Text, heard.IsFinal);
                }
            }
            catch (Exception e)
            {
                failures++;
                Log.Instance.Warning($"Listening to user {ear.UserId} in {Place} broke off ({failures}): {e.Message}");

                if (failures == FailuresToShow)
                {
                    _problem.SetFor(ear.Client, "Your voice doesn't reach the ring now. The buttons still work.");
                }
            }

            await Task.Delay(BeforeListeningAgain * Math.Pow(2, failures));
        }

        CloseEar(ear);
    }

    private void Understand(Ear ear, string text, bool isFinal)
    {
        if (!_halls.TryGetValue(ear.Client, out var hall))
        {
            return;
        }

        // Noise comes back as a note in brackets, such as "(coughs)"
        var words = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim();
        var isFight = hall.With(b => b.Phase == Phase.Fight);

        var commands = ear.Listener.Hear(words, isFinal, Environment.TickCount64 / 1000.0).TakeLast(3).ToList();

        // Neither a command nor advice of the other coach may reach this fighter or show on this page
        if (words.Length > 0 && IsFromNextSeat(hall, ear))
        {
            Log.Instance.Debug($"Words heard by user {ear.UserId} came from the other coach in {Place}");
            return;
        }

        foreach (var command in isFight ? commands : [])
        {
            double loud, quiet;

            lock (ear.Loudness)
            {
                (loud, quiet) = (ear.Loudness.Loud, ear.Loudness.Quiet);
            }

            ear.IsUnclear = false;
            var result = Order(hall, ear.Who, command, loud);
            Log.Instance.Debug($"{command} in {Place}: {result}, {quiet * 1000:0} ms after the last sound, loudness {loud:0.0}");
        }

        lock (ear.Said)
        {
            ear.SaidAt = Environment.TickCount64;
            _hearing.SetFor(ear.Client, ear.Said + words);

            if (isFinal)
            {
                ear.IsUnclear = false;
                ear.Said.Append(words).Append(words.Length > 0 ? " " : "");
            }
        }
    }

    /// <summary>Once the coach has paused, the whole advice goes to the AI.</summary>
    private void EndAdvice(Ear ear, long now)
    {
        string said;

        lock (ear.Said)
        {
            if (ear.Said.Length == 0 || !Pause.IsAdviceOver((now - ear.SaidAt) / 1000.0, ear.Loudness.Quiet, ear.IsHeld))
            {
                return;
            }

            said = ear.Said.ToString().Trim();
            ear.Said.Clear();
        }

        if (!_halls.TryGetValue(ear.Client, out var hall))
        {
            return;
        }

        if (hall.With(b => b.Phase == Phase.Fight))
        {
            _hearing.SetFor(ear.Client, "");
        }

        if (said.Any(char.IsLetterOrDigit))
        {
            Consider(hall, ear.Who, said);
        }
    }

    /// <summary>Two coaches in one room are heard by both phones, so a word counts for the phone where it is louder.</summary>
    private bool IsFromNextSeat(Hall hall, Ear mine)
    {
        var other = hall.Corners[1 - mine.Who].Client is { } client && client != mine.Client ? _ears.GetValueOrDefault(client) : null;

        if (other is not { IsHeld: true })
        {
            return false;
        }

        lock (mine.Loudness)
        {
            return Loudness.IsEcho(mine.Loudness, other.Loudness);
        }
    }
}
