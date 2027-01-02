/// <summary>The radio of each page: one voice at a time, what matters most first, and nothing that is no longer true.</summary>
public partial class ContrailApp
{
    // Google keeps nothing of what this voice reads and trains nothing on it (data/ai/ai_models.json in the platform's repository), so the lines may name pilots
    private const SpeechGeneratorModel VoiceModel = SpeechGeneratorModel.GoogleChirp3;
    private const string ControllerVoice = "Aoede";
    private const string ControllerName = "Tower";

    // About a third of a megabyte each
    private const int KeptClips = 50;

    // Speech costs money, so a page that is left open for hours goes on in writing
    private const int VoicedLinesPerHour = 220;
    private const int VoicedLinesPerDay = 900;

    // A translation costs money and is kept for everybody, so one person starts few
    private const int NewLanguagesPerDay = 2;

    private static readonly TimeSpan LongestMaking = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestLine = TimeSpan.FromSeconds(22);

    /// <summary>What the page shows of the radio.</summary>
    private sealed record Caption(string Speaker, string Text, bool IsMe);

    /// <summary>The radio in one aeroplane.</summary>
    private sealed class Receiver(string userId, double now)
    {
        public string UserId => userId;

        public Lock Gate { get; } = new();

        public RadioQueue Queue { get; } = new(now);

        public string Language { get; set; } = Languages.English;

        public bool IsMuted { get; set; }

        /// <summary>The day whose spoken lines are used up. The radio goes on as text until that day is over.</summary>
        public DateOnly? HeardEnoughOn { get; set; }

        public AudioPlayback? Voice { get; set; }

        /// <summary>Counts what was shown, so that an old line does not wipe a new one.</summary>
        public int Shown { get; set; }

        /// <summary>What was said lately between this pilot and the controller.</summary>
        public Queue<string> Talk { get; } = new();
    }

    private readonly ConcurrentDictionary<int, Receiver> _receivers = new();
    private readonly ConcurrentDictionary<string, Phrasebook> _phrases = new();
    private readonly ConcurrentDictionary<string, Lazy<Task<Phrasebook?>>> _translations = new();
    private readonly ClientReactive<Caption?> _caption = new(null);
    private readonly Allowance _voicedLines = new(VoicedLinesPerHour, TimeSpan.FromHours(1));
    private readonly Clips<AudioClip> _clips = new(KeptClips);
    private readonly Allowance _newLanguages = new(NewLanguagesPerDay, TimeSpan.FromDays(1));

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task StartRadioAsync()
    {
        _phrases[Languages.English] = Phrasebook.FromJson(Languages.English, await app.Files.Private.ReadTextAsync($"phrases/{Languages.English}.json"));

        foreach (var file in await app.Files.Private.ListAsync("phrases/"))
        {
            var code = Path.GetFileNameWithoutExtension(file.Path);

            if (Path.GetExtension(file.Path) == ".json" && Languages.Codes.Contains(code) && !_phrases.ContainsKey(code))
            {
                var phrases = Phrasebook.FromJson(code, await app.Files.Private.ReadTextAsync($"phrases/{code}.json"));

                // A file that lacks a newer phrase is skipped here, and translated again when somebody speaks its language
                if (Phrasebook.WhyNotUse(_phrases[Languages.English].Phrases, phrases.Phrases) == null)
                {
                    _phrases[code] = phrases;
                }
            }
        }
    }

    /// <summary>Gives a pilot a radio, with the name and the habits they had before, and greets them.</summary>
    private async Task TuneInAsync(Pilot pilot, string? locale)
    {
        var receiver = _receivers[pilot.Id] = new Receiver(pilot.UserId, Now);

        // Gives the page time to draw the sky before the greeting
        var settling = Task.Delay(TimeSpan.FromSeconds(2.5));
        var habits = await LoadHabitsAsync(pilot.UserId);
        receiver.IsMuted = habits.IsMuted;
        _isMuted.SetFor(pilot.Id, habits.IsMuted);

        if (habits.Name.Length > 0)
        {
            lock (_gate)
            {
                pilot.Name = habits.Name;
                Show(pilot);
                ShowPeople();
            }
        }

        await Task.WhenAll(settling, SpeakLanguageAsync(receiver, Languages.Of(habits.Language.Length > 0 ? habits.Language : locale)));
        Broadcast(new RadioLine(pilot.Id, habits.Landings + habits.Jobs > 0 ? "welcome.back" : "welcome", new Dictionary<string, Word> { ["name"] = new Word.Name(pilot.Name) }, Urgency.ToYou, Now, 12));
    }

    private void TuneOut(int client)
    {
        if (_receivers.TryRemove(client, out var receiver))
        {
            receiver.Voice?.Stop();
        }

        _placedAt.TryRemove(client, out _);
        _isOpen.TryRemove(client, out _);
        _drawings.TryRemove(client, out _);
        _hasTrails.TryRemove(client, out _);
    }

    // ---------- languages ----------

    /// <summary>Changes the language that somebody is spoken to in, when there are phrases for it.</summary>
    private async Task SpeakLanguageAsync(Receiver receiver, string language)
    {
        if (language == receiver.Language)
        {
            return;
        }

        if (await PhrasebookAsync(language, receiver.UserId) != null)
        {
            receiver.Language = language;
        }
    }

    /// <param name="userId">Who wants it. A language that nobody has spoken here costs a translation, which counts against this person's day.</param>
    private async Task<Phrasebook?> PhrasebookAsync(string language, string userId)
    {
        if (_phrases.TryGetValue(language, out var known))
        {
            return known;
        }

        if (!_translations.ContainsKey(language) && (!_newLanguages.Take(userId, DateTimeOffset.UtcNow) || !await MayUseAsync(userId, "languages", NewLanguagesPerDay)))
        {
            Log.Instance.Info($"User {userId} has started enough translations for today, so {language} waits for somebody else");
            return null;
        }

        var made = await _translations.GetOrAdd(language, l => new(() => TranslateAsync(l))).Value;

        if (made != null)
        {
            _phrases[language] = made;
        }
        else
        {
            // The next one who speaks it gets another try
            _translations.TryRemove(language, out _);
        }

        return made;
    }

    // ---------- what is said next ----------

    private void Broadcast(RadioLine line)
    {
        if (_receivers.TryGetValue(line.To, out var receiver))
        {
            Queue(line.To, receiver, new Queued(_phrases[receiver.Language].Say(line.Phrase, line.Words), line.Urgency, line.At, line.GoodFor, line.Speaker));
        }
    }

    private void Queue(int client, Receiver receiver, Queued line)
    {
        receiver.Queue.Add(line, Now);
        Next(client, receiver);
    }

    /// <summary>Says the next thing, if nobody is talking.</summary>
    private void Next(int client, Receiver receiver)
    {
        if (receiver.Queue.Next(Now) is (var line, var cut))
        {
            PlayAsync(client, receiver, line, cut).ObserveInBackground();
        }
    }

    private async Task CountVoiceAsync(Receiver receiver)
    {
        var day = Today;

        if (!await MayUseAsync(receiver.UserId, "lines", VoicedLinesPerDay))
        {
            receiver.HeardEnoughOn = day;
        }
    }

    /// <param name="cut">Finishes when the line has to stop, for the pilot or for something urgent.</param>
    private async Task PlayAsync(int client, Receiver receiver, Queued line, Task cut)
    {
        var watch = Stopwatch.StartNew();

        try
        {
            if (!receiver.IsMuted && receiver.HeardEnoughOn != Today && _voicedLines.Take(receiver.UserId, DateTimeOffset.UtcNow))
            {
                // Playing doesn't wait for the count, so the voice stops one line after the daily limit
                CountVoiceAsync(receiver).ObserveInBackground();
                await VoiceAsync(client, receiver, line, cut);
            }
            else
            {
                Write(client, receiver, line);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Client {client} in sky {app.SessionIdentity.Sky} only read a line and did not hear it: {e.Message}");
            Write(client, receiver, line);
        }

        // Without a voice there still has to be time to read it, unless something urgent or the pilot cut it off
        var reading = TimeSpan.FromMilliseconds(600 + line.Said.Shown.Length * 42) - watch.Elapsed;

        if (reading > TimeSpan.Zero && line.Urgency != Urgency.Now)
        {
            await Task.WhenAny(Task.Delay(reading), cut);
        }

        var shown = receiver.Shown;
        receiver.Voice = null;
        receiver.Queue.Finish(Now);
        Next(client, receiver);
        await Task.Delay(1600);

        if (receiver.Shown == shown && !receiver.Queue.IsBusy(Now))
        {
            _caption.SetFor(client, null);
        }
    }

    private void Write(int client, Receiver receiver, Queued line) => Write(client, receiver, new Caption(line.Speaker ?? ControllerName, line.Said.Shown, false));

    private void Write(int client, Receiver receiver, Caption caption)
    {
        receiver.Shown++;
        _caption.SetFor(client, caption);
    }

    private async Task VoiceAsync(int client, Receiver receiver, Queued line, Task cut)
    {
        var name = line.Speaker is { } speaker ? ComputerRounds.All.First(c => c.Name == speaker).Voice : ControllerVoice;
        var making = ClipAsync(line.Said.Spoken, name, receiver.Language);

        var first = await Task.WhenAny(making, cut, Task.Delay(LongestMaking));

        if (first == cut)
        {
            // A line that is cut off before its voice is there is not said at all
            return;
        }

        var clip = first == making ? await making : throw new TimeoutException("The voice took too long");
        Write(client, receiver, line);
        var voice = Audio.Play(MediaTargets.To(client), clip, new PlayOptions
        {
            Slot = "speech",
            Mode = AudioMixMode.Replace,
            Volume = line.Speaker == null ? 1 : 0.6f,
            Effects = line.Speaker == null ? RadioSound.Tower : RadioSound.Aeroplane,
        });
        receiver.Voice = voice;
        await Task.WhenAny(voice.Completion, Task.Delay(LongestLine), cut);

        if (!voice.Completion.IsCompleted)
        {
            voice.Stop();
        }
        else if (voice.Completion is { IsCompletedSuccessfully: true, Result: AudioPlaybackOutcome.Failed })
        {
            throw voice.Error ?? new InvalidOperationException("The voice did not play");
        }
    }

    // ---------- voices ----------

    /// <summary>A line as sound. The advice on the way down is the same for everybody, so it is made once.</summary>
    private Task<AudioClip> ClipAsync(string text, string voice, string language) =>
        // On a thread of its own, because a voice service that can't be reached may hold its caller for longer than a line may wait
        _clips.Get($"{voice} {language} {text}", () => Task.Run(() => MakeClipAsync(text, voice, language)));

    private async Task<AudioClip> MakeClipAsync(string text, string voice, string language)
    {
        var clock = Stopwatch.StartNew();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
        stop.CancelAfter(LongestMaking);
        using var speaker = new SpeechGenerator(VoiceModel);
        var (samples, rate, channels) = (new List<float>(), 0, 1);

        await foreach (var chunk in speaker.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = text, Language = Languages.VoiceLocaleOf(language), VoiceId = voice }, stop.Token))
        {
            samples.AddRange(chunk.Samples);
            (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
        }

        Log.Instance.Debug($"A line of {text.Length} letters took {clock.Elapsed.TotalSeconds:0.00} s to make");
        return samples.Count > 0 ? new AudioClip(samples.ToArray(), rate, channels) : throw new InvalidOperationException("The voice came back empty");
    }
}
