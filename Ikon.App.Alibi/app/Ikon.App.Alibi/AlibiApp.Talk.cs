/// <summary>The talking: from a question said aloud to an answer in the suspect's own voice, and what happens when two cards meet.</summary>
public partial class AlibiApp
{
    private const LLMModel Actor = LLMModel.Gemini35FlashLite;

    // Takes over when the actor is late, or its answer didn't keep to the facts
    private const LLMModel SecondActor = LLMModel.Gpt54Mini;
    private const SpeechRecognizerModel Ears = SpeechRecognizerModel.WhisperLarge3Turbo;
    private const SpeechGeneratorModel Voices = SpeechGeneratorModel.ElevenFlash25;

    // Slower and livelier. Confessions are spoken before anybody needs them, so there is time for it
    private const SpeechGeneratorModel StageVoices = SpeechGeneratorModel.Eleven3;
    private const string NarratorVoice = "River";
    private const string NarratorSlot = "narrator";

    private const int Remembered = 8;
    private const int QuestionsPerMinute = 15;
    private const float MusicVolume = 0.16f;

    private static readonly TimeSpan LongestAnswer = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan LongestSpeaking = TimeSpan.FromSeconds(12);

    // When the cards have met, as the page draws it (ClashView in AlibiApp.View.Clash.cs)
    private static readonly TimeSpan BeforeImpact = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan BeforeConfession = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan AfterWords = TimeSpan.FromMilliseconds(1400);
    private static readonly TimeSpan MissHold = TimeSpan.FromMilliseconds(2600);

    private readonly VisemeAnalyzer _lips = new();
    private readonly ConcurrentDictionary<string, AudioClip> _sounds = new();

    // What each suspect has been asked and has answered, so that they remember it
    private readonly ConcurrentDictionary<int, IReadOnlyList<(string By, string Question, string Answer)>> _memories = new();
    private readonly ConcurrentDictionary<int, AudioClip> _confessions = new();

    // The answer each suspect is giving. A new question from the same person cuts it short
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _answers = new();

    // Which suspect each page holds down while its person talks
    private readonly ConcurrentDictionary<int, int> _heldBy = new();
    private readonly ConcurrentDictionary<string, Queue<long>> _askedAt = new();
    private int _moments;

    // A voice would read "*taps the table*" aloud
    [GeneratedRegex(@"\*[^*]*\*")]
    private static partial Regex StageDirection();

    private static string SlotOf(int who) => $"suspect-{who}";

    private async Task PrepareSoundsAsync()
    {
        foreach (var name in new[] { "card", "miss", "crack", "win" })
        {
            _sounds[name] = await AudioClip.DecodeAsync(await app.Files.Public.ReadBytesAsync($"sounds/{name}.mp3"), "audio/mpeg");
        }

        Audio.Play(MediaTargets.Everyone, new Uri(await app.Files.Public.GetAbsoluteUrlAsync("sounds/music.mp3")), new PlayOptions { Slot = "music", Mode = AudioMixMode.Replace, Loop = true, Volume = MusicVolume });
    }

    private bool IsLoud(int client) => _hasSound.ValueFor(client);

    /// <summary>The pages that make a sound meant for everybody: the big screen if there is one, so that a table full of phones doesn't echo.</summary>
    private int[] Loud()
    {
        var clients = app.Clients.Select(c => c.SessionId).Where(IsLoud).ToArray();
        var screens = clients.Where(_bigScreens.Contains).ToArray();
        return screens.Length > 0 ? screens : clients;
    }

    private void PlaySound(string name, int? only = null)
    {
        var targets = only is { } client ? (IsLoud(client) ? [client] : []) : Loud();

        if (targets.Length > 0 && _sounds.TryGetValue(name, out var sound))
        {
            Audio.Play(MediaTargets.To(targets), sound);
        }
    }

    private void ToggleSound()
    {
        _hasSound.Value = !_hasSound.Value;
        var me = MediaTargets.To(ReactiveScope.ClientId);
        Audio.SetSlotVolume(me, "music", _hasSound.Value ? 1 : 0);

        if (!_hasSound.Value)
        {
            for (var who = 0; who < _talks.Value.Count; who++)
            {
                Audio.Stop(me, SlotOf(who));
            }

            Audio.Stop(me, NarratorSlot);
        }
    }

    /// <summary>A person holds a suspect down and talks. The bar's own microphone takes care of itself.</summary>
    private void ListenToPresses()
    {
        Audio.UseSpeechRecognition(Ears);

        Audio.SpeechRecognizedAsync += async args =>
        {
            if (_heldBy.TryRemove(args.ClientSessionId, out var who))
            {
                try
                {
                    Ask(who, args.Text);
                }
                catch (UserException refused)
                {
                    SetTalk(who, t => t.IsBusy ? t : t with { Mood = Mood.Calm });
                    _problem.SetFor(args.ClientSessionId, refused.Message);
                }
            }
        };

        Audio.SpeechNotRecognizedAsync += async args =>
        {
            if (!_heldBy.TryRemove(args.ClientSessionId, out var who))
            {
                return;
            }

            SetTalk(who, t => t.IsBusy ? t : t with { Mood = Mood.Calm });

            // A quick tap only chooses the suspect
            if (args.Reason is SpeechNotRecognizedReason.NoSignal or SpeechNotRecognizedReason.Error)
            {
                _problem.SetFor(args.ClientSessionId, args.Reason == SpeechNotRecognizedReason.NoSignal ? "The microphone is silent. Check which one your device uses, or type." : "That wasn't heard. Say it again, or type.");
            }
        };
    }

    private void Choose(int who)
    {
        _chosen.Value = who;
        _held.Value = null;
        _problem.Value = null;
    }

    private void HoldDown(int who)
    {
        Choose(who);

        if (!IsTaken(who, NameOf(ReactiveScope.UserId)))
        {
            _heldBy[ReactiveScope.ClientId] = who;
            Hush(who);
            SetTalk(who, t => t with { Mood = Mood.Listening });
        }
    }

    private string NameOf(string user) => _detectives.Value.FirstOrDefault(d => d.Id == user)?.Name ?? "";

    /// <summary>Whether a suspect has no ear for this person now: they think, or talk with somebody else.</summary>
    private bool IsTaken(int who, string name) => _talks.Value[who] is { IsBusy: true } talk && (talk.IsThinking || talk.By != name);

    private void Hush(int who)
    {
        if (_answers.TryRemove(who, out var answer))
        {
            answer.Cancel();
        }

        Audio.Stop(MediaTargets.Everyone, SlotOf(who));
        SetTalk(who, t => t.Hushed());
    }

    /// <summary>Asks a suspect, for the person whose press or words this is.</summary>
    private void Ask(int who, string words)
    {
        words = Rules.Clean(words, Rules.LongestQuestion);

        if (_play.Value is not { } play || who >= play.Case.Suspects.Count)
        {
            return;
        }

        if (Rules.WhyNotAsk(play, words) is { } reason)
        {
            throw new UserException(reason);
        }

        var (client, user) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var me = NameOf(user);
        CancellationToken stop;

        lock (_gate)
        {
            if (IsTaken(who, me))
            {
                var (name, by) = (play.Case.Suspects[who].Name, _talks.Value[who].By);
                throw new UserException(by == me ? $"{name} is still thinking." : by.Length > 0 ? $"{name} is talking with {by}. Ask somebody else." : $"{name} is talking. Wait a moment.");
            }

            LimitQuestions(user);
            Use(user, a => a.WhyNotAsk(), a => a.Ask(opens: play.Began == null));
            Hush(who);
            var answer = CancellationTokenSource.CreateLinkedTokenSource(_run.Token);
            _answers[who] = answer;
            stop = answer.Token;
            // The others see the question when it has passed the check, with the answer
            SetTalk(who, t => t with { By = me, Question = "", Words = "", Mood = Mood.Thinking, IsThinking = true });
        }

        Choose(who);
        _draft.Value = "";
        _asked.Value = words;

        // AnswerAsync catches what goes wrong itself
        _ = Task.Run(() => AnswerAsync(who, words, client, user, stop));
    }

    private void LimitQuestions(string user)
    {
        var asked = _askedAt.GetOrAdd(user, _ => new Queue<long>());

        lock (asked)
        {
            var now = Environment.TickCount64;

            while (asked.TryPeek(out var first) && now - first > 60_000)
            {
                asked.Dequeue();
            }

            if (asked.Count >= QuestionsPerMinute)
            {
                throw new UserException("Everybody needs to catch their breath. Ask again in a moment.");
            }

            asked.Enqueue(now);
        }
    }

    private async Task AnswerAsync(int who, string question, int client, string user, CancellationToken stop)
    {
        try
        {
            var clock = Stopwatch.StartNew();
            var (answer, told) = await ThinkAsync(who, question, stop);
            var thought = clock.Elapsed.TotalSeconds;
            var say = Rules.Clean(StageDirection().Replace(answer.Say, "").Replace("…", ".").Replace("...", "."), 300);

            // The voice is made while the words are checked, and nobody hears it before they have passed
            var checking = IsFriendlyAsync($"{question}\n{say}");
            var heard = "";
            await SpeakAsync(who, say, _bigScreens.Contains(client) || IsLoud(client) ? [client] : [], checking, () =>
            {
                heard = $"{clock.Elapsed.TotalSeconds:0.0} s";
                var isFirst = _play.Value is { Began: null };
                var play = Change(stop, p => Rules.TurnUp(Rules.Ask(p, DateTimeOffset.UtcNow), told.Select(t => Card.Of(who, t))));
                var isTouchy = !play.Caught.Contains(who) && told.Contains(play.Case.Plot.Touchy[who]);
                SetTalk(who, t => t with { Question = question, Words = say, Mood = isTouchy ? Mood.Nervous : answer.Face is Mood.Listening or Mood.Thinking ? Mood.Calm : answer.Face, IsThinking = false, IsSpeaking = true });
                _memories[who] = [.. _memories.GetValueOrDefault(who, []).TakeLast(Remembered - 1), (user, question, say)];
                _hint.Value = null;

                if (told.Count > 0)
                {
                    PlaySound("card", client);
                }

                if (isFirst)
                {
                    Began(play, user);
                }
            }, stop);
            Log.Instance.Info($"Suspect {who} of case {_play.Value?.Case.Id} answered: thought {thought:0.0} s, heard after {heard}, told {told.Count}");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Another case has been opened, or the same person has asked something else
            return;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Suspect {who} of case {_play.Value?.Case.Id} did not answer: {e.Message}");
            _problem.SetFor(client, e is UserException refused ? refused.Message : "The suspect didn't catch that. Ask again.");
        }

        if (!stop.IsCancellationRequested)
        {
            SetTalk(who, t => t with { IsThinking = false, IsSpeaking = false, Mood = t.IsThinking ? Mood.Calm : t.Mood });
        }
    }

    /// <summary>Has the AI answer as the suspect, and holds the answer to what that suspect knows.</summary>
    private async Task<(Answer Answer, IReadOnlyList<int> Told)> ThinkAsync(int who, string question, CancellationToken stop)
    {
        var play = _play.Value!;
        var before = string.Join("\n", _memories.GetValueOrDefault(who, []).Select(m => $"Detective: {m.Question}\nYou: {m.Answer}"));
        string? refused = null;

        foreach (var model in new[] { Actor, SecondActor })
        {
            try
            {
                var answer = await Emerge.Run<Answer>(model, pass =>
                {
                    pass.SystemPrompt = $"{Script.Suspect}\n\n{Testimony.BriefOf(play, who)}";
                    pass.Command = $"""
                        {(before.Length > 0 ? $"Said so far:\n{before}\n" : "")}
                        The detective says: «{question.Replace('«', '"').Replace('»', '"')}»
                        {(refused == null ? "" : $"Your first answer can't be used: {refused}")}
                        """;
                    pass.ReasoningEffort = ReasoningEffort.None;
                }, stop).AsTask().WaitAsync(LongestAnswer, stop);
                (var told, refused) = Testimony.Check(play, who, question, answer);

                if (refused == null)
                {
                    return (answer, told);
                }

                Log.Instance.Info($"An answer of suspect {who} in case {play.Case.Id} was refused: {refused}");
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"{model} gave no answer for suspect {who} in case {play.Case.Id}: {e.Message}");
            }
        }

        throw new UserException($"{play.Case.Suspects[who].Name} is lost for words. Ask in another way.");
    }

    /// <summary>Speaks as a suspect and returns when they are done.</summary>
    /// <param name="checking">Whether the words may be said. The voice waits for it.</param>
    /// <param name="onHeard">Runs when the words may be shown: with the first sound, or without one when there is no voice.</param>
    private async Task SpeakAsync(int who, string words, int[] clients, Task<bool> checking, Action onHeard, CancellationToken stop)
    {
        var play = _play.Value!;
        LiveAudioPlayback? voice = null;
        var isShown = false;

        async Task ShowAsync()
        {
            if (!isShown)
            {
                if (!await checking)
                {
                    throw new UserException($"{play.Case.Suspects[who].Name} pretends not to have heard that. Ask something else.");
                }

                isShown = true;
                onHeard();
            }
        }

        if (clients.Length > 0)
        {
            using var late = CancellationTokenSource.CreateLinkedTokenSource(stop);
            late.CancelAfter(LongestSpeaking);

            try
            {
                using var speaker = new SpeechGenerator(Voices);

                await foreach (var chunk in speaker.GenerateSpeechAsync(new SpeechGeneratorConfig { Text = words, VoiceId = play.Case.Suspects[who].Voice }, late.Token))
                {
                    await ShowAsync();
                    voice ??= Audio.PlayLive(MediaTargets.To(clients), chunk.SampleRate, chunk.ChannelCount, OptionsOf(who), maxBufferAhead: TimeSpan.FromSeconds(30));

                    if (!await voice.WriteAsync(chunk.Samples))
                    {
                        break;
                    }
                }
            }
            catch (Exception e) when (e is not UserException && !stop.IsCancellationRequested)
            {
                // The words can be read all the same
                Log.Instance.Warning($"The voice of suspect {who} in case {play.Case.Id} failed: {e.Message}");
            }
        }

        await ShowAsync();
        voice?.Complete();
        await (voice != null ? Task.WhenAny(voice.Completion, Task.Delay(LongestSpeaking, stop)) : Task.Delay(ReadingTime(words), stop));
    }

    private PlayOptions OptionsOf(int who) => new() { Slot = SlotOf(who), Mode = AudioMixMode.Replace, Analyzers = [_lips], Duck = [new SlotDuck("music", 0.35f)] };

    private static TimeSpan ReadingTime(string words) => TimeSpan.FromSeconds(1.2 + words.Length * 0.055);

    private async Task SayAloudAsync(int who, string words, CancellationToken stop)
    {
        try
        {
            await SpeakAsync(who, words, Loud(), Task.FromResult(true), () => SetTalk(who, t => t with { IsSpeaking = true }), stop);
            SetTalk(who, t => t with { IsSpeaking = false });
        }
        catch (OperationCanceledException)
        {
            // Another case has been opened
        }
    }

    private async Task NarrateAsync(string words, CancellationToken stop)
    {
        try
        {
            // The flourish comes first
            await Task.Delay(TimeSpan.FromSeconds(2), stop);

            if (Loud() is { Length: > 0 } loud)
            {
                Audio.Speak(MediaTargets.To(loud), words, new SpeechOptions { Model = Voices, Voice = NarratorVoice }, new PlayOptions { Slot = NarratorSlot, Duck = [new SlotDuck("music", 0.35f)] });
            }
        }
        catch (OperationCanceledException)
        {
            // Another case has been opened
        }
    }

    /// <summary>Has the confessions spoken in advance, so that a suspect who is caught bursts out at once.</summary>
    private async Task PrepareConfessionsAsync(Case c, CancellationToken stop) =>
        await Task.WhenAll(c.Plot.Lies.Select(async lie =>
        {
            try
            {
                using var speaker = new SpeechGenerator(StageVoices);
                var (samples, rate, channels) = (new List<float>(), 0, 1);

                await foreach (var chunk in speaker.GenerateSpeechAsync(new SpeechGeneratorConfig
                {
                    Text = c.Suspects[lie.Suspect].Confession,
                    VoiceId = c.Suspects[lie.Suspect].Voice,
                    Instructions = "Caught red-handed in a comedy: gasps, bursts out with it, flustered, fast and a little too loud, then relieved",
                }, stop))
                {
                    samples.AddRange(chunk.Samples);
                    (rate, channels) = (chunk.SampleRate, chunk.ChannelCount);
                }

                _confessions[lie.Suspect] = new AudioClip(samples.ToArray(), rate, channels);
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                // The suspect's everyday voice says it then
                Log.Instance.Warning($"The confession of suspect {lie.Suspect} in case {c.Id} was not spoken in advance: {e.Message}");
            }
            catch (OperationCanceledException)
            {
                // Another case has been opened
            }
        }));

    /// <summary>Lays two cards against each other, in front of everybody.</summary>
    private void Lay(Card a, Card b)
    {
        _lifted.Value = null;
        _held.Value = null;

        if (_play.Value is not { } before)
        {
            return;
        }

        if (Rules.WhyNotLay(before, a, b) is { } reason)
        {
            throw new UserException(reason);
        }

        if (_moment.Value != null)
        {
            throw new UserException("Somebody else is laying two cards. Wait a moment.");
        }

        var screen = Screen.Of(before);
        var me = NameOf(ReactiveScope.UserId);
        Clash clash;
        CancellationToken stop;

        lock (_gate)
        {
            stop = _run.Token;
            (var after, clash) = Rules.Lay(_play.Value, a, b);
            _play.Value = after;
            _moment.Value = new Moment(++_moments, screen.Find(a)!, screen.Find(b)!, clash.Liar, clash.Liar is { } liar ? after.Case.Suspects[liar].Confession : "", me);
        }

        _hint.Value = null;

        // ClashAsync catches what goes wrong itself
        _ = Task.Run(() => ClashAsync(clash.Liar, stop));
    }

    private async Task ClashAsync(int? liar, CancellationToken stop)
    {
        try
        {
            await Task.Delay(BeforeImpact, stop);

            if (liar is not { } who)
            {
                PlaySound("miss");
                await Task.Delay(MissHold - BeforeImpact, stop);
                return;
            }

            // Whatever they were saying, they stop
            Hush(who);
            PlaySound("crack");
            var words = _play.Value!.Case.Suspects[who].Confession;
            SetTalk(who, t => t with { Torn = t.Torn + 1, Mood = Mood.Shocked, Words = words, Question = "", By = "" });
            await Task.Delay(BeforeConfession - BeforeImpact, stop);

            if (_confessions.TryGetValue(who, out var clip) && Loud() is { Length: > 0 } loud)
            {
                SetTalk(who, t => t with { IsSpeaking = true });
                await Task.WhenAny(Audio.Play(MediaTargets.To(loud), clip, OptionsOf(who)).Completion, Task.Delay(LongestSpeaking, stop));
                SetTalk(who, t => t with { IsSpeaking = false });
            }
            else
            {
                await SayAloudAsync(who, words, stop);
            }

            SetTalk(who, t => t with { Mood = Mood.Sad });
            await Task.Delay(AfterWords, stop);
        }
        catch (OperationCanceledException)
        {
            // Another case has been opened
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Two cards that met in room {app.SessionIdentity.Room} were not shown to the end: {e}");
        }
        finally
        {
            if (!stop.IsCancellationRequested)
            {
                _moment.Value = null;
            }
        }
    }
}
