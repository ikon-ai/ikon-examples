/// <summary>
/// The microphone. The teller taps to open it and taps again to close it, and may talk for as long as they like. The app collects the sound itself in pieces of
/// at most a minute and a half: each piece is counted in the database when it begins and goes to the recognizer only when it is full or the microphone closes, and only if the count allowed it
/// and there is a sound in it. A microphone that hears nothing for a minute is closed, so that one left open in an empty room does not go on listening.
/// </summary>
public partial class HeirloomApp
{
    // Its provider keeps no sound and no words and trains on nothing. Never put one here that trains on voices or keeps them
    private const SpeechRecognizerModel Recognizer = SpeechRecognizerModel.DeepgramNova3General;

    // One piece never costs more than this much listening. Talking that goes on begins the next piece
    private static readonly TimeSpan LongestPiece = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan LongestListening = TimeSpan.FromSeconds(40);

    // A teller who thinks is quiet for some seconds. After this long without a sound, nobody is telling
    private static readonly TimeSpan LongestQuiet = TimeSpan.FromSeconds(60);

    /// <summary>A piece of talking that is being collected.</summary>
    /// <param name="WhyNot">Why nobody listens to it, or null. The day's count is asked when the piece begins.</param>
    /// <param name="Began">The book and the sitting that the microphone was opened in.</param>
    /// <param name="Asked">The question that was on the page then.</param>
    /// <param name="At">When this piece began.</param>
    /// <param name="Tongue">The language of the book when the microphone was opened, which the recognizer is told.</param>
    /// <param name="Telling">Everything said since the microphone was opened, which this piece is a part of.</param>
    private sealed record Held(string UserId, Take Take, Task<string?> WhyNot, Moment Began, Put? Asked, DateTimeOffset At, Tongue Tongue, Telling Telling);

    // A page opens its microphone once and then sends one take after another on it, so the sound's format is kept between takes
    private readonly ConcurrentDictionary<(int Client, string Stream), (int Rate, int Channels)> _formats = new();
    private readonly ConcurrentDictionary<(int Client, string Stream), Held> _takes = new();

    // Every piece asks the database, so there is a limit on how often a microphone can be opened that nobody who is telling a story will reach
    private readonly Allowance _opening = new(most: 20, TimeSpan.FromSeconds(60));

    // How many microphones are open. Read and written with the gate held
    private int _listening;

    // What was said is written down one piece after another, in the order it was said
    private Task _writingDown = Task.CompletedTask;

    private void ListenToTheTeller()
    {
        Audio.AudioInputStreamBeginAsync += async args => _formats[(args.ClientSessionId, args.StreamId)] = (args.SampleRate, args.ChannelCount);

        Audio.AudioInputFrameAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);

            if (args.IsFirst)
            {
                BeginTake(key, args.ClientContext.UserId);
            }

            Collect(key, args.Samples);

            if (args.IsLast)
            {
                EndTake(key);
            }
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            var key = (args.ClientSessionId, args.StreamId);
            _formats.TryRemove(key, out _);
            EndTake(key);
        };
    }

    private Held NewPiece(string userId, (int Rate, int Channels) format, Moment began, Put? asked, Tongue tongue, Telling telling)
    {
        // Outside a sitting nobody listens, and nothing is counted
        if (began.Sitting.Length == 0)
        {
            return new Held(userId, new Take(format.Rate, format.Channels, LongestPiece), Task.FromResult<string?>("m.begin.first"), began, asked, DateTimeOffset.UtcNow, tongue, telling);
        }

        var whyNot = _opening.Take(userId, DateTimeOffset.UtcNow) ? WhyNotAsync(userId, Costly.Talk) : Task.FromResult<string?>("m.moment");
        return new Held(userId, new Take(format.Rate, format.Channels, LongestPiece), whyNot, began, asked, DateTimeOffset.UtcNow, tongue, telling);
    }

    private void BeginTake((int Client, string Stream) key, string userId)
    {
        // A take whose end never came is written down as far as it got
        EndTake(key);

        if (app.Clients[key.Client] == null || !_formats.TryGetValue(key, out var format))
        {
            return;
        }

        lock (_gate)
        {
            _takes[key] = NewPiece(userId, format, Here, _interview?.Now, _tongue, new Telling(_interview?.Number ?? 0));
            _listening++;

            // The interviewer stops at once when the teller starts
            Hush();
            Show(d => d with { IsListening = true, IsSpeaking = false });
        }
    }

    private void Collect((int Client, string Stream) key, ReadOnlyMemory<float> samples)
    {
        var rest = samples;

        while (rest.Length > 0 && _takes.TryGetValue(key, out var held))
        {
            int taken;
            bool isFull;
            TimeSpan quiet;

            lock (held.Take)
            {
                taken = held.Take.Add(rest.Span);
                isFull = held.Take.IsFull;
                quiet = held.Take.QuietFor(held.Telling.Quiet);
            }

            rest = rest[taken..];

            if (quiet >= LongestQuiet)
            {
                CloseQuiet(key, held);
                break;
            }

            if (!isFull)
            {
                break;
            }

            // The piece is full and the teller is still talking: it is written down now, and the next piece begins with its own count
            held.Telling.Quiet = quiet;

            if (_formats.TryGetValue(key, out var format) && _takes.TryUpdate(key, NewPiece(held.UserId, format, held.Began, held.Asked, held.Tongue, held.Telling), held))
            {
                WriteDown(key.Client, held, isLast: false);
            }
            else
            {
                break;
            }
        }
    }

    /// <summary>Nobody has made a sound for a minute: the telling ends, the page's microphone is closed, and the page says so. What was said before is written down as ever.</summary>
    private void CloseQuiet((int Client, string Stream) key, Held held)
    {
        if (held.Telling.Tells())
        {
            Tell(key.Client, "m.mic.closed");
        }

        EndTake(key);
        CloseMicrophoneAsync(key).ObserveInBackground();
    }

    private async Task CloseMicrophoneAsync((int Client, string Stream) key)
    {
        try
        {
            await ClientFunctions.StopCaptureAsync(key.Stream, key.Client, app.StoppingToken);
        }
        catch (Exception e)
        {
            // The telling has ended here whatever the page does: what its microphone still sends is not collected
            Log.Instance.Warning($"The microphone of a page of user {UserId} could not be closed after a minute without sound: {e.GetType().Name}");
        }
    }

    /// <summary>The microphone has closed, or its page has gone. What was collected is the teller's story either way, so it is written down.</summary>
    private void EndTake((int Client, string Stream) key)
    {
        if (!_takes.TryRemove(key, out var held))
        {
            return;
        }

        lock (_gate)
        {
            _listening = Math.Max(0, _listening - 1);
            Show(d => d with { IsListening = _listening > 0 });
        }

        WriteDown(key.Client, held, isLast: true);
    }

    private void EndTakes(int client)
    {
        foreach (var key in _takes.Keys.Where(k => k.Client == client).ToList())
        {
            EndTake(key);
        }

        foreach (var key in _formats.Keys.Where(k => k.Client == client).ToList())
        {
            _formats.TryRemove(key, out _);
        }
    }

    /// <param name="isLast">The microphone closed after this piece, so the interviewer answers it with the next question.</param>
    private void WriteDown(int client, Held held, bool isLast)
    {
        lock (_gate)
        {
            _writing++;
            Show(d => d with { IsWriting = true });
            var before = _writingDown;
            _writingDown = After(before, () => ListenAsync(client, held, isLast));
        }
    }

    private async Task After(Task before, Func<Task> work)
    {
        try
        {
            // What failed before has told its own page
            await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await work();
        }
        catch (Exception e)
        {
            Log.Instance.Error($"A piece of what user {UserId} said was not written down: {e.GetType().Name}");
            Tell(null, "m.not.written");
        }
        finally
        {
            lock (_gate)
            {
                _writing = Math.Max(0, _writing - 1);
                Show(d => d with { IsWriting = _writing > 0 });
            }
        }
    }

    /// <summary>Tells the page that pressed, or every page of the teller when that page has gone, in the book's language.</summary>
    /// <param name="key">The key of the message in <see cref="Texts"/>.</param>
    private void Tell(int? client, string key)
    {
        string words;

        lock (_gate)
        {
            words = Texts.Of(_tongue, key);
        }

        if (client is { } one && app.Clients[one] != null)
        {
            _problem.SetFor(one, words);
            return;
        }

        foreach (var page in app.Clients.Where(c => c.Parameters.Book is not { Length: > 0 }))
        {
            _problem.SetFor(page.SessionId, words);
        }
    }

    /// <summary>One piece of talking: when the day's count allows it, it is written down and goes into the book. After the last piece the telling ends, whatever that piece held.</summary>
    private async Task ListenAsync(int client, Held held, bool isLast)
    {
        Task<string?>? writing = null;
        var words = await WrittenDownAsync(client, held);
        var clock = Stopwatch.StartNew();

        if (words != null)
        {
            writing = await HearAsync(held.UserId, client, words, held.Began, held.Asked, held.At, held.Tongue, isTyped: false, isLast, held.Telling);
        }

        if (isLast)
        {
            await EndTellingAsync(held.UserId, client, held.Began, held.Asked, held.Tongue, held.Telling, writing, clock);
        }
    }

    /// <returns>The words of a piece, or null when it was not listened to, held no sound or no words, or the recognizer failed, which the telling is told.</returns>
    private async Task<string?> WrittenDownAsync(int client, Held held)
    {
        var reason = await held.WhyNot;
        float[] sound;
        TimeSpan length;

        lock (held.Take)
        {
            (sound, length) = (held.Take.IsWorthHearing ? held.Take.Sound() : [], held.Take.Length);
        }

        Log.Instance.Debug($"A piece of talking of user {held.UserId} ended after {length.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s{(reason == null ? "" : " and was not listened to")}");

        if (reason != null)
        {
            // Nothing of the voice was sent on, and the teller is told why, once for a telling
            if (held.Telling.Tells())
            {
                Tell(client, reason);
            }

            return null;
        }

        if (sound.Length == 0)
        {
            return null;
        }

        string text;
        var clock = Stopwatch.StartNew();

        try
        {
            using var recognizer = new SpeechRecognizer(Recognizer);
            text = (await recognizer.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig { Samples = sound, SampleRate = held.Take.Rate, ChannelCount = 1, Language = Tongues.Code(held.Tongue) }).WaitAsync(LongestListening)).Text ?? "";
        }
        catch (Exception e)
        {
            // The piece stays counted, so nobody can go on without a limit while the recognizer fails. The end of the telling says that a part was missed
            Log.Instance.Warning($"A piece of talking of user {held.UserId} was not written down: {e.GetType().Name}");
            held.Telling.Missed();
            return null;
        }

        Log.Instance.Info(FormattableString.Invariant($"A piece of {length.TotalSeconds:0.0} s of talking of user {held.UserId} was written down in {clock.Elapsed.TotalSeconds:0.0} s"));

        // Noise comes back as a note in brackets, such as "(coughs)"
        var words = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", "").Trim();
        return words.Any(char.IsLetterOrDigit) ? words : null;
    }
}
