/// <summary>The microphones: people hear each other, and each person's words become lines.</summary>
public partial class MinutesApp
{
    // Its provider keeps no sound and no words and trains on nothing, which many live recognizers do: 'ikon model show' tells
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.DeepgramNova3General;

    // Shorter cuts sentences in two at every breath, longer makes everybody wait for the table
    private static readonly TimeSpan EndOfTurn = TimeSpan.FromMilliseconds(500);

    // Listening costs by the second of sound, so a silent microphone sends nothing after this
    private static readonly TimeSpan SilenceToStop = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan BeforeVoice = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan VoiceTail = TimeSpan.FromMilliseconds(250);

    // A page that opens its microphone or camera again by itself does so at once, so the app waits only this long
    private static readonly TimeSpan BeforeOpeningAgain = TimeSpan.FromSeconds(1);

    private const float QuietestVoice = 0.008f;
    private const float VoiceOverNoise = 3f;

    // How much sound is counted at a time against the day's limit
    private const int SecondsCounted = 10;

    // Breaks happen now and then in a long call, so only breaks in a row are shown
    private const int FailuresToShow = 3;

    // Enough for speech, and a third of what a browser sends
    private const int HeardRate = 16000;

    private readonly GroupAudioMixer _mixer = new();
    private readonly ConcurrentDictionary<string, Microphone> _microphones = new();

    /// <summary>The format of each stream of sound that comes in, whether or not its owner is in the call.</summary>
    private readonly ConcurrentDictionary<string, (int Rate, int Channels)> _formats = new();

    /// <summary>One open microphone, and what is known about the sound in it.</summary>
    private sealed class Microphone(int client, string person, string userId, int rate, int channels)
    {
        public int Client => client;
        public string Person => person;
        public string UserId => userId;
        public int Rate => rate;
        public int Channels => channels;

        public Queue<float[]> Before { get; } = new();
        public Channel<float[]>? Sound { get; set; }
        public float Noise { get; set; } = QuietestVoice;
        public int Failures { get; set; }

        /// <summary>The samples that the recognizer got and that are not counted yet.</summary>
        public int Uncounted { get; set; }

        /// <summary>Whether the person has been told that the AI has stopped listening to them.</summary>
        public bool IsTold { get; set; }

        /// <summary>When the first voice after the last line was heard, in seconds of the call. Null in silence.</summary>
        public double? VoiceFrom { get; set; }

        public double VoiceTo { get; set; } = double.MinValue;
    }

    private async Task OpenMicrophoneAsync()
    {
        try
        {
            _microphone.Value = await ClientFunctions.StartAudioCaptureAsync(ClientAudioCaptureOptions.Default with { EchoCancellation = true });
        }
        catch (Exception e)
        {
            Log.Instance.Info($"The microphone of client {ReactiveScope.ClientId} in call {CallTag} did not open: {e.Message}");
            throw new UserException("Your microphone is blocked. Allow it in the browser and press the microphone.");
        }
    }

    private async Task CloseMicrophoneAsync()
    {
        if (_microphone.Value is { } stream)
        {
            _microphone.Value = null;
            await ClientFunctions.StopCaptureAsync(stream);
        }
    }

    private void ListenToMicrophones()
    {
        Audio.AudioInputStreamBeginAsync += async args => _formats[KeyOf(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);

        Audio.AudioInputFrameAsync += async args =>
        {
            var key = KeyOf(args.ClientSessionId, args.StreamId);

            if ((_microphones.GetValueOrDefault(key) ?? Open(key, args.ClientSessionId)) is { } microphone)
            {
                _mixer.WriteSamples(key, args.Samples, microphone.Rate, microphone.Channels);
                Hear(microphone, args.Samples);
            }
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            var key = KeyOf(args.ClientSessionId, args.StreamId);
            _formats.TryRemove(key, out _);
            Close(key);
            OpenAgainAsync(args.ClientSessionId, _microphone, () => _microphones.Values.Any(m => m.Client == args.ClientSessionId), OpenMicrophoneAsync).ObserveInBackground();
        };
        MixAsync().ObserveInBackground();
    }

    /// <summary>
    /// Opens a microphone or a camera that nobody closed. A dropped connection ends its stream, and the page comes back
    /// without it: the button would say that it is on while nobody hears or sees the person.
    /// </summary>
    private async Task OpenAgainAsync(int client, ClientReactive<string?> stream, Func<bool> isOpen, Func<Task> open)
    {
        var ended = stream.ValueFor(client);
        await Task.Delay(BeforeOpeningAgain, app.StoppingToken);

        if (ended == null || stream.ValueFor(client) != ended || isOpen() || !_present.ContainsKey(client))
        {
            return;
        }

        stream.SetFor(client, null);

        try
        {
            await ClientFunctions.StopCaptureAsync(ended);
            await open();
        }
        catch (Exception e)
        {
            // The button shows by now that it is off, and pressing it opens it
            Log.Instance.Info($"A microphone or camera of client {client} in call {CallTag} did not open again: {e.Message}");
            _problem.SetFor(client, "Your connection broke, and your microphone or camera is off. Turn it on again.");
        }
    }

    private static string KeyOf(int client, string stream) => $"{client}:{stream}";

    /// <summary>
    /// Opens a microphone when sound comes from somebody in the call. Its stream may be an old one: a browser that stops
    /// and starts a microphone goes on with the same stream, and somebody who left and came back begins no new one.
    /// </summary>
    private Microphone? Open(string key, int client)
    {
        if (!_formats.TryGetValue(key, out var format) || !_present.TryGetValue(client, out var person) || !_users.TryGetValue(client, out var user))
        {
            return null;
        }

        _mixer.AddStream(key, client);
        return _microphones[key] = new Microphone(client, person, user, format.Rate, format.Channels);
    }

    private void CloseMicrophones(int client)
    {
        foreach (var key in _microphones.Where(m => m.Value.Client == client).Select(m => m.Key).ToList())
        {
            Close(key);
        }
    }

    private void Close(string key)
    {
        if (_microphones.TryRemove(key, out var microphone))
        {
            _mixer.RemoveStream(key);
            _talking.Remove(microphone.Person);
            StopHearing(microphone);
        }
    }

    /// <summary>This is the only way that voices reach the others, so it starts again after a failure.</summary>
    private async Task MixAsync()
    {
        while (!app.StoppingToken.IsCancellationRequested)
        {
            try
            {
                await foreach (var (client, frame) in _mixer.StreamAsync(app.StoppingToken))
                {
                    await Audio.Raw.SendFrameAsync(MediaTargets.To([client]), frame.StreamId, frame.Samples, frame.SampleRate, frame.ChannelCount, frame.IsFirst, frame.IsLast);
                }
            }
            catch (OperationCanceledException) when (app.StoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"The voices in call {CallTag} broke off and start again: {e}");
                await Task.Delay(500);
            }
        }
    }

    /// <summary>Follows one frame of sound: whether somebody talks, and whether the recognizer needs to hear it.</summary>
    private void Hear(Microphone microphone, ReadOnlySpan<float> samples)
    {
        var sound = new float[AudioResampler.CalculateResampledFrameCount(samples.Length / microphone.Channels, microphone.Rate, HeardRate)];
        AudioResampler.Resample(samples, sound, microphone.Rate, HeardRate, microphone.Channels, 1);

        var now = Now;
        var loudness = LoudnessOf(sound);
        var isVoice = loudness > Math.Max(QuietestVoice, microphone.Noise * VoiceOverNoise);
        // The noise of the room is learned quickly downwards and slowly upwards, so that a long sentence doesn't become noise
        microphone.Noise = loudness < microphone.Noise ? loudness : microphone.Noise + ((loudness - microphone.Noise) * 0.002f);

        if (isVoice)
        {
            microphone.VoiceTo = now;
            microphone.VoiceFrom ??= now;
        }

        if (now - microphone.VoiceTo < VoiceTail.TotalSeconds)
        {
            _talking.Add(microphone.Person);
        }
        else
        {
            _talking.Remove(microphone.Person);
        }

        if (_isPaused.Value)
        {
            StopHearing(microphone);
            return;
        }

        if (microphone.Sound == null)
        {
            microphone.Before.Enqueue(sound);

            while (microphone.Before.Sum(s => s.Length) > BeforeVoice.TotalSeconds * HeardRate)
            {
                microphone.Before.Dequeue();
            }

            if (!isVoice || !MayListen(microphone))
            {
                return;
            }

            microphone.Sound = Channel.CreateBounded<float[]>(new BoundedChannelOptions(3000) { FullMode = BoundedChannelFullMode.DropOldest });
            RecognizeAsync(microphone, microphone.Sound.Reader).ObserveInBackground();

            while (microphone.Before.TryDequeue(out var before))
            {
                microphone.Sound.Writer.TryWrite(before);
                microphone.Uncounted += before.Length;
            }

            return;
        }

        microphone.Sound.Writer.TryWrite(sound);
        microphone.Uncounted += sound.Length;

        if (microphone.Uncounted >= SecondsCounted * HeardRate)
        {
            Count(microphone);
        }

        if (now - microphone.VoiceTo > SilenceToStop.TotalSeconds || !MayListen(microphone))
        {
            StopHearing(microphone);
        }
    }

    /// <summary>The AI costs by what it hears, so a day and a call have a limit. The people go on hearing each other.</summary>
    private bool MayListen(Microphone microphone)
    {
        var isFull = Rules.IsFull(_call.Value);

        if (!isFull && !AllowanceOf(microphone.UserId).IsUsedUp)
        {
            return true;
        }

        if (!microphone.IsTold)
        {
            microphone.IsTold = true;
            _problem.SetFor(microphone.Client, isFull ? "This call is too long for the AI to go on listening. Start a new one for more." : "The AI has listened to you enough for today. The others still hear you.");
        }

        return false;
    }

    private void Count(Microphone microphone)
    {
        // Rounded up, so that many short words are not free
        var seconds = (microphone.Uncounted + HeardRate - 1) / HeardRate;
        microphone.Uncounted = 0;

        if (seconds > 0)
        {
            Use(microphone.UserId, allowance => allowance.Use(seconds));
        }
    }

    private static float LoudnessOf(ReadOnlySpan<float> sound)
    {
        var sum = 0f;

        foreach (var sample in sound)
        {
            sum += sample * sample;
        }

        return MathF.Sqrt(sum / Math.Max(1, sound.Length));
    }

    private void StopHearing(Microphone microphone)
    {
        Count(microphone);
        microphone.Sound?.Writer.TryComplete();
        microphone.Sound = null;
        microphone.VoiceFrom = null;
    }

    private async Task RecognizeAsync(Microphone microphone, ChannelReader<float[]> sound)
    {
        var said = new StringBuilder();
        var (drafts, doubts) = (new List<string>(), new List<Doubt>());
        var language = Languages.Of(_speaks.ValueFor(microphone.Client)).Code;

        try
        {
            using var recognizer = new SpeechRecognizer(Ears);
            var config = new RecognizeContinuousSpeechConfig
            {
                Language = Languages.ForEars(language),
                SampleRate = HeardRate,
                ChannelCount = 1,
                InterimResults = true,
                TurnDetection = SpeechTurnDetection.Silence,
                EndOfTurnSilence = EndOfTurn,
            };

            await foreach (var heard in recognizer.RecognizeContinuousSpeechAsync(config, sound.ReadAllAsync()))
            {
                microphone.Failures = 0;

                if (heard.IsFinal)
                {
                    Take(heard.Text);
                }
                else
                {
                    drafts.Add(heard.Text);
                }

                if (heard.IsEndOfTurn)
                {
                    Finish(microphone, said, doubts);
                }
                else
                {
                    SaysNow(microphone.Person, said + (heard.IsFinal ? "" : Amounts.WithNamedSigns(heard.Text, _call.Value.Currencies)));
                }
            }
        }
        catch (Exception e)
        {
            microphone.Failures++;

            // What it had understood so far is better than a hole in the talk
            if (drafts.Count > 0)
            {
                Take(drafts[^1]);
            }

            Finish(microphone, said, doubts);
            Log.Instance.Warning($"Listening to client {microphone.Client} in call {CallTag} broke off ({microphone.Failures}): {e}");

            if (microphone.Failures == FailuresToShow)
            {
                _problem.SetFor(microphone.Client, "Your words are not written down at the moment. The others still hear you.");
            }

            // The next word opens a new recognition, after a pause that grows while it keeps failing
            await Task.Delay(TimeSpan.FromSeconds(Math.Min(10, microphone.Failures)));

            if (microphone.Sound?.Reader == sound)
            {
                StopHearing(microphone);
            }
        }

        Finish(microphone, said, doubts);

        void Take(string words)
        {
            var (text, open) = Amounts.Hear(said.ToString(), words.Trim(), drafts, _call.Value.Currencies, language);
            said.Append(text).Append(' ');
            doubts.AddRange(open);
            drafts.Clear();
        }
    }

    private void Finish(Microphone microphone, StringBuilder said, List<Doubt> open)
    {
        // Noise comes back as a note in brackets, such as "(coughs)"
        var text = Regex.Replace(said.ToString(), @"\([^)]*\)|\[[^\]]*\]", "").Trim();
        said.Clear();
        ImmutableList<Doubt> doubts = [.. open];
        open.Clear();
        SaysNow(microphone.Person, null);

        var to = Math.Max(microphone.VoiceTo, 0);
        var from = Math.Min(microphone.VoiceFrom ?? to, to);
        microphone.VoiceFrom = null;

        if (text.Any(char.IsLetterOrDigit))
        {
            Say(microphone.Person, text, from, to, doubts);
        }
    }

    /// <summary>Writes down what somebody said, and wakes the scribe.</summary>
    private void Say(string person, string text, double from, double to, ImmutableList<Doubt> doubts)
    {
        if (Echo.IsOf(_call.Value.Lines, person, text, from, to))
        {
            Log.Instance.Debug($"Left out an echo of {text.Length} characters in call {CallTag}");
            return;
        }

        Line? line = null;
        Change(c =>
        {
            (var next, line) = Rules.Say(c, person, text, from, to, doubts);
            return next;
        });

        if (line != null)
        {
            _toScribe.Writer.TryWrite(true);
        }
    }

    /// <param name="words">What the person has said so far, or null when they have stopped.</param>
    private void SaysNow(string person, string? words)
    {
        lock (_gate)
        {
            _live.Value = string.IsNullOrWhiteSpace(words) ? _live.Value.Remove(person) : _live.Value.SetItem(person, words.Trim());
        }
    }

    private void Pause()
    {
        _isPaused.Value = !_isPaused.Value;

        if (_isPaused.Value)
        {
            lock (_gate)
            {
                _live.Value = _live.Value.Clear();
            }
        }
    }
}
