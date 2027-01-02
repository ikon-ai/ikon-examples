/// <summary>The talk buttons: a press is heard in the language of its half, and its words show in that half while it lasts.</summary>
public partial class BetweenUsApp
{
    // Deepgram keeps no sound and no words, and trains on nothing. Many other live recognizers keep or train on what they hear.
    // 'ikon model show <model>' says what a model's provider does
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.DeepgramNova3General;

    // Enough for speech, and a third of the data a browser sends
    private const int HeardRate = 16000;

    // The page keeps the microphone open this long after the button is let go, so the last syllable is not cut. It is part of the wait for
    // the translation, so it is as short as that allows
    private const int AfterRelease = 150;

    // The tries a press may begin before its words are settled: each costs a translation and two checks
    private const int MostGuesses = 3;

    // Words that have stood still for this long while the button is held are tried
    private static readonly TimeSpan SteadyWords = TimeSpan.FromMilliseconds(350);

    // The recognizer has this long to settle its last words once the sound has ended
    private static readonly TimeSpan LongestSettling = TimeSpan.FromSeconds(6);

    /// <summary>One press of a talk button.</summary>
    /// <param name="turn">How often the halves had changed places when it began. A press from before a change belongs to no half any more.</param>
    private sealed class Take(int page, string stream, string userId, Side side, int talk, int turn, int rate, int channels)
    {
        private readonly Lock _lock = new();
        private readonly StringBuilder _settled = new();
        private string _unsettled = "";

        public int Page => page;
        public string Stream => stream;
        public string UserId => userId;
        public Side Side => side;
        public int Talk => talk;
        public int Turn => turn;
        public int Rate => rate;
        public int Channels => channels;
        public Channel<float[]> Sound { get; } = Channel.CreateBounded<float[]>(new BoundedChannelOptions(1500) { FullMode = BoundedChannelFullMode.DropOldest });
        public List<double> Confidences { get; } = [];

        /// <summary>The frames heard so far, at the rate of the microphone.</summary>
        public long Frames { get; set; }

        /// <summary>When the button was let go, or the press was cut. Zero while it is held.</summary>
        public long ReleasedAt { get; set; }

        public bool IsCut { get; set; }

        /// <summary>Completes with the words heard up to the release, which are the recognizer's guess for the last of them.</summary>
        public TaskCompletionSource<string> Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Words
        {
            get
            {
                lock (_lock)
                {
                    return $"{_settled}{_unsettled}".Trim();
                }
            }
        }

        public string Settled
        {
            get
            {
                lock (_lock)
                {
                    return _settled.ToString().Trim();
                }
            }
        }

        public void Hear(string text, bool isSettled)
        {
            lock (_lock)
            {
                if (isSettled)
                {
                    _settled.Append(text.Trim()).Append(' ');
                    _unsettled = "";
                }
                else
                {
                    _unsettled = text;
                }
            }
        }
    }

    private readonly ConcurrentDictionary<(int Page, string Stream), Take> _takes = new();

    /// <summary>The format of each stream of sound that a page has begun.</summary>
    private readonly ConcurrentDictionary<(int Page, string Stream), (int Rate, int Channels)> _formats = new();

    // The half whose talk button is held on each page. The sound of a press does not say which button it came from: the button does,
    // when the press starts, and takes it back when the press stops
    private readonly ConcurrentDictionary<int, Side> _pressed = new();

    // The first sound of a press that came before its button had said which half it is
    private readonly ConcurrentDictionary<(int Page, string Stream), List<float[]>> _unplaced = new();
    private const int MostUnplaced = 100;

    private void ListenToMicrophones()
    {
        Audio.AudioInputStreamBeginAsync += async args => _formats[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);

        // Returns at once: the app reads no other message while this runs. Counting, recognizing and translating happen in HearAsync
        Audio.AudioInputFrameAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);

            // A page begins its stream once and starts each later press on it, so IsFirst on a frame is the sign of a new press
            if (args.IsFirst)
            {
                if (_takes.TryRemove(key, out var before))
                {
                    Release(before);
                }

                _unplaced[key] = [];
            }

            if (_unplaced.TryGetValue(key, out var early))
            {
                if (_pressed.TryGetValue(args.ClientSessionId, out var side))
                {
                    _unplaced.TryRemove(key, out _);

                    if (Open(key, args.UserId, side) is { } opened)
                    {
                        foreach (var samples in early)
                        {
                            opened.Frames += samples.Length / opened.Channels;
                            opened.Sound.Writer.TryWrite(ForRecognizer(samples, opened));
                        }
                    }
                }
                else if (args.IsLast || early.Count >= MostUnplaced)
                {
                    // No button said that it was pressed, so this sound is not recognized
                    _unplaced.TryRemove(key, out _);
                    return;
                }
                else
                {
                    early.Add(args.Samples);
                    return;
                }
            }

            if (!_takes.TryGetValue(key, out var take))
            {
                return;
            }

            take.Frames += args.Samples.Length / take.Channels;

            if (take.Frames > take.Rate * Allowance.LongestPress.TotalSeconds)
            {
                // The button may be held for longer, but nothing more of this press is heard or paid for
                take.IsCut = true;
                _takes.TryRemove(KeyValuePair.Create(key, take));
                Release(take);
                return;
            }

            take.Sound.Writer.TryWrite(ForRecognizer(args.Samples, take));

            if (args.IsLast)
            {
                _takes.TryRemove(KeyValuePair.Create(key, take));
                Release(take);
            }
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            _formats.TryRemove((args.ClientSessionId, args.StreamId), out _);
            _unplaced.TryRemove((args.ClientSessionId, args.StreamId), out _);

            if (_takes.TryRemove((args.ClientSessionId, args.StreamId), out var take))
            {
                Release(take);
            }
        };
    }

    /// <summary>Begins a press, when its half may talk now.</summary>
    private Take? Open((int Page, string Stream) key, string userId, Side side)
    {
        if (!_formats.TryGetValue(key, out var format))
        {
            return null;
        }

        var (room, why) = Change(r =>
        {
            var next = Rules.Begin(r, userId, side);
            return (next, (next, Rules.WhyNotTalk(r, userId, side)));
        });

        if (why != null)
        {
            return null;
        }

        var take = new Take(key.Page, key.Stream, userId, side, room.Talk, Volatile.Read(ref _turns), format.Rate, format.Channels);
        _takes[key] = take;
        _begun.TryAdd(room.Talk, _keeper.Now);

        // Whoever talks is not talked over, and the microphone does not write down the voice of the phone
        HushVoice();
        StopSample();
        Tell(side, null);
        HearAsync(take).ObserveInBackground(Unobserved);
        return take;
    }

    /// <summary>The button was let go, or the press ended some other way. The sound that came is still recognized.</summary>
    private void Release(Take take)
    {
        take.ReleasedAt = Stopwatch.GetTimestamp();
        take.Sound.Writer.TryComplete();
        take.Released.TrySetResult(take.Words);
        Change(room => room.Talk == take.Talk ? Rules.Rest(room, take.Side) : room);
    }

    private void CloseMicrophones(Func<Take, bool> which)
    {
        foreach (var (key, take) in _takes.Where(t => which(t.Value)).ToList())
        {
            if (_takes.TryRemove(KeyValuePair.Create(key, take)))
            {
                Release(take);
            }
        }
    }

    private static float[] ForRecognizer(ReadOnlySpan<float> samples, Take take)
    {
        var sound = new float[AudioResampler.CalculateResampledFrameCount(samples.Length / take.Channels, take.Rate, HeardRate)];
        AudioResampler.Resample(samples, sound, take.Rate, HeardRate, take.Channels, 1);
        return sound;
    }

    private async Task HearAsync(Take take)
    {
        // The tries begun on words the recognizer had not settled yet, by those words and the two languages
        var guesses = new Dictionary<(string Words, string From, string To), Attempt>();
        Attempt? adopted = null;
        var steady = 0;
        using var givenUp = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);

        // The translator starts on the words heard so far, while the recognizer still settles the last of them. When the settled words
        // are the same, their translation is already under way or done
        Attempt? Guess(string heard, int most)
        {
            var words = Hearing.Words(heard);
            var room = _room.Value;

            if (!words.Any(char.IsLetterOrDigit) || Rules.IsCut(words) || room.Talk != take.Talk || take.Turn != Volatile.Read(ref _turns) || !room.Holds(take.UserId, take.Side))
            {
                return null;
            }

            var key = (Hearing.Exactly(words), room.Languages[take.Side], room.Languages[Rules.Other(take.Side)]);

            lock (guesses)
            {
                if (guesses.TryGetValue(key, out var begun))
                {
                    return begun;
                }

                return guesses.Count < most ? guesses[key] = Try(take.UserId, take.Side, words, key.Item2, key.Item3, Rules.Context(room, int.MaxValue)) : null;
            }
        }

        try
        {
            // Counted before any sound goes to the recognizer. The sound waits in the take meanwhile
            if (await WhyNotTakeAsync(take.UserId, Costly.Presses) is { } why)
            {
                Tell(take.Side, why);
                return;
            }

            // The words at the release are the best guess of all, so its voice is made too
            var guessing = take.Released.Task.ContinueWith(released => Guess(released.Result, MostGuesses)?.WantVoice(VoiceAsync), TaskScheduler.Default);
            _ = take.Released.Task.ContinueWith(_ => givenUp.CancelAfter(LongestSettling), TaskScheduler.Default);

            using var recognizer = new SpeechRecognizer(Ears);
            var config = new RecognizeContinuousSpeechConfig
            {
                Language = Languages.ForEars(_room.Value.Languages[take.Side]),
                SampleRate = HeardRate,
                ChannelCount = 1,
                InterimResults = true,
                Timestamps = SpeechTimestamps.Word,
            };

            try
            {
                await foreach (var heard in recognizer.RecognizeContinuousSpeechAsync(config, take.Sound.Reader.ReadAllAsync(), givenUp.Token))
                {
                    take.Hear(heard.Text, heard.IsFinal);

                    if (heard.IsFinal)
                    {
                        // A recognizer that gives no number for a word gives one for the whole piece
                        take.Confidences.AddRange(heard.Words.Count > 0 ? heard.Words.Select(w => w.Confidence) : string.IsNullOrWhiteSpace(heard.Text) ? [] : [heard.Confidence]);
                    }

                    if (take.ReleasedAt != 0)
                    {
                        continue;
                    }

                    SaysNow(take, take.Words);

                    // Somebody who has finished and still holds the button: the words stand still, and a try on them saves the wait after the release
                    var version = Interlocked.Increment(ref steady);
                    _ = Task.Delay(SteadyWords, givenUp.Token).ContinueWith(_ =>
                    {
                        if (version == Volatile.Read(ref steady) && take.ReleasedAt == 0)
                        {
                            Guess(take.Words, MostGuesses - 1);
                        }
                    }, TaskContinuationOptions.OnlyOnRanToCompletion);
                }
            }
            catch (OperationCanceledException) when (!app.StoppingToken.IsCancellationRequested)
            {
                // The recognizer did not end in time. What it settled before is what was heard
            }

            await take.Released.Task;
            await guessing;
            var settledAt = Stopwatch.GetTimestamp();
            var words = Hearing.Words(take.Settled);
            var judged = Hearing.Judge(words, take.Confidences);

            // Words the recognizer never settled are not in the line, so the line may lack its end
            var isWhole = !take.IsCut && !Rules.IsCut(words) && Hearing.Exactly(take.Words) == Hearing.Exactly(words);
            SaysNow(take, null);
            Log.Instance.Debug(string.Create(CultureInfo.InvariantCulture, $"A press in conversation {Tag} had {take.Confidences.Count} words, the least certain at {(take.Confidences.Count > 0 ? take.Confidences.Min() : 0):F2} and {(take.Confidences.Count > 0 ? take.Confidences.Average() : 0):F2} on average: {judged}"));

            if (judged == Heard.Nothing)
            {
                TellPage(take, "unheard");
                return;
            }

            // The halves may have changed places since the press began, and then its half and its language are another's
            var (line, whyNot) = Change(room =>
            {
                var isMine = take.Turn == Volatile.Read(ref _turns);
                var (next, said) = isMine ? Rules.Say(room, take.Talk, take.UserId, take.Side, words, judged == Heard.Sure && isWhole) : (room, null);
                return (next, (said, said != null ? null : isMine && room.Talk == take.Talk ? Rules.WhyNotTalk(room, take.UserId, take.Side) ?? "refused" : "refused"));
            });

            if (line == null)
            {
                // The conversation ended or the half went to another phone while this was said. Its speaker is told that nobody got it
                TellPage(take, whyNot ?? "refused");
                return;
            }

            if (take.IsCut || Rules.IsCut(words))
            {
                // The line is shown as unsure, so its speaker sees where it stops before anything is passed on
                Tell(take.Side, "cut");
            }

            if (line.State == LineState.Translating)
            {
                lock (guesses)
                {
                    adopted = guesses.GetValueOrDefault((Hearing.Exactly(line.Original), line.From, line.To));
                }

                await DeliverAsync(line, take.Talk, adopted, new Timing(take.ReleasedAt, settledAt, adopted != null));
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"A press in conversation {Tag} was not heard: {e.GetType().Name}");
            TellPage(take, "failed");
        }
        finally
        {
            SaysNow(take, null);

            // The page may never have sent a last frame
            Change(room => room.Talk == take.Talk ? Rules.Rest(room, take.Side) : room);

            // A try on words that were not the line is paid for and thrown away
            lock (guesses)
            {
                foreach (var guess in guesses.Values.Where(g => g != adopted))
                {
                    guess.Drop();
                }
            }
        }
    }

    /// <summary>Tells the speaker of a press something, in their half when their phone still holds it and on the page they pressed otherwise.</summary>
    private void TellPage(Take take, string key)
    {
        if (take.Turn == Volatile.Read(ref _turns) && _room.Value.Holds(take.UserId, take.Side))
        {
            Tell(take.Side, key);
        }
        else if (app.Clients.Any(c => c.SessionId == take.Page))
        {
            Notify(take.Page, key);
        }
    }

    /// <param name="words">What the half has said so far in this press, or null when the press is over.</param>
    private void SaysNow(Take take, string? words)
    {
        lock (_gate)
        {
            var live = _live.Value;
            var next = string.IsNullOrWhiteSpace(words) || _room.Value.Talk != take.Talk ? live.Remove(take.Side) : live.SetItem(take.Side, Rules.Clean(words, Rules.LongestLine));

            if (!ReferenceEquals(next, live))
            {
                _live.Value = next;
            }
        }
    }
}
