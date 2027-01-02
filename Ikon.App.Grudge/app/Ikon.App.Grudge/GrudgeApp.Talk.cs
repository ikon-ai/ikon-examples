/// <summary>What the boss says and hears. Everything that he claims about somebody is a ready phrase with the true numbers in it.</summary>
public partial class GrudgeApp
{
    private static readonly TimeSpan LongestAnswering = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan BetweenGreetings = TimeSpan.FromSeconds(45);

    private readonly ConcurrentDictionary<string, Phrases> _phrases = new();
    private readonly Voice _voice = new();
    private readonly ConcurrentDictionary<string, int> _talks = new();
    private int _mood;
    private Deal _deal;
    private int _lineNo;
    private DateTimeOffset _greetedAt;

    private Language LanguageOf(Arena.Person? person) => Languages.ForLocale((person is { Client: > 0 } ? app.Clients[person.Client] : app.Clients.FirstOrDefault())?.Context.Locale);

    private async Task<Phrases> PhrasesAsync(Language language)
    {
        if (!_phrases.TryGetValue(language.Code, out var phrases))
        {
            phrases = _phrases[language.Code] = Phrases.FromJson(await app.Files.Private.ReadTextAsync($"phrases/{language.Code}.json"));
        }

        return phrases;
    }

    /// <summary>Says something from the ready phrases, in the language of the person he talks to.</summary>
    private async Task SayAsync(int seat, Func<Phrases, string[]> choose, bool isReady = false)
    {
        var language = LanguageOf(_arena.People.FirstOrDefault(p => p.Seat == seat));
        await SpeakAsync(string.Join(' ', choose(await PhrasesAsync(language))), language, isReady, isPaid: _isRoundPaid);
    }

    /// <param name="isReady">The sound is made once and kept, so it costs next to nothing.</param>
    /// <param name="isPaid">Somebody has some of today's share left for it. Otherwise he only writes.</param>
    private async Task SpeakAsync(string line, Language language, bool isReady = false, bool isPaid = false)
    {
        var number = Interlocked.Increment(ref _lineNo);
        var ears = app.Clients.Where(c => _card.ValueFor(c.SessionId) == null && !_isMuted.ValueFor(c.UserId)).Select(c => c.SessionId).ToArray();
        var reading = TimeSpan.FromMilliseconds(1200 + line.Length * 50);
        var shown = Stopwatch.StartNew();

        void Begin()
        {
            if (_lineNo == number)
            {
                _line.Value = line;
                shown.Restart();
            }
        }

        try
        {
            if (ears.Length > 0 && (isReady || isPaid))
            {
                await _voice.SayAsync(Audio, ears, line, language.Code, isReady, Begin, app.StoppingToken);
            }
            else
            {
                Begin();
            }
        }
        catch (Exception e) when (!app.StoppingToken.IsCancellationRequested)
        {
            // It is still there to read
            Log.Instance.Warning($"The boss of room {app.SessionIdentity.Room} was only written, not heard: {e.Message}");
            Begin();
        }

        if (reading > shown.Elapsed)
        {
            await Task.Delay(reading - shown.Elapsed, app.StoppingToken);
        }

        if (_lineNo == number)
        {
            _line.Value = "";
        }
    }

    /// <summary>He remembers somebody who comes back.</summary>
    private async Task GreetAsync(string userId, string name, string locale)
    {
        var now = DateTimeOffset.UtcNow;

        // If he greeted everybody in a crowd, nobody else could speak, and during a fight he does not greet at all
        if (now - _greetedAt < BetweenGreetings || _arena.Boss.Mode != BossMode.Preens || _isFinishing)
        {
            return;
        }

        _greetedAt = now;
        var language = Languages.ForLocale(locale);
        var phrases = await PhrasesAsync(language);
        Habit? habit = null;
        var isPaid = false;

        try
        {
            habit = await FindTallyAsync(userId) is { } tally ? Habits.Find([(name, tally)]).FirstOrDefault(h => h.Kind != HabitKind.HelpsSameFriend) : null;
            isPaid = habit != null && await WhyNotAsync(userId, Costly.Greeting) == null;
        }
        catch (Exception e)
        {
            // Then he greets like anybody
            Log.Instance.Warning($"What user {userId} did before could not be read: {e.Message}");
        }

        await SpeakAsync(habit == null ? Phrases.One(phrases.Hello, Random.Shared) : phrases.Fact(habit, Random.Shared), language, isReady: habit == null, isPaid);
    }

    /// <summary>Somebody says something to him, between two fights.</summary>
    private async Task TalkAsync(string words)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        words = words.Trim();

        if (words.Length == 0 || !CanTalk(_arena.Boss.Mode))
        {
            return;
        }

        words = words.Length > Words.LongestTalk ? words[..Words.LongestTalk] : words;
        var language = Languages.ForLocale(app.Clients[client]?.Context.Locale);
        var phrases = await PhrasesAsync(language);
        var hasTalkedEnough = _talks.AddOrUpdate(userId, 1, (_, n) => n + 1) > Temper.TalksEach;

        if (!hasTalkedEnough)
        {
            _problem.Value = await WhyNotAsync(userId, Costly.Answer);
            hasTalkedEnough = _problem.ValueFor(client) != null;
        }

        if (hasTalkedEnough)
        {
            await SpeakAsync(Phrases.One(phrases.Deaf, Random.Shared), language, isReady: true);
            return;
        }

        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            limit.CancelAfter(LongestAnswering);
            var reply = await Emerge.Run<ReplyDraft>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = ReplyDraft.Guide;
                pass.Command = $"""
                    His mood, from -3 furious to 3 flattered: {_mood}
                    He has {(_deal == Deal.None ? "promised nothing yet" : "already made his one promise")}.
                    If their language is unclear, answer in {language.English}.

                    Somebody says to him:
                    {JsonSerializer.Serialize(words)}
                    """;
                pass.ReasoningEffort = ReasoningEffort.Minimal;
            }, limit.Token).AsTask();
            var says = reply.Says.Trim();

            if (!Words.IsAnswer(says) || !await IsForAllAgesAsync(says))
            {
                await SpeakAsync(Phrases.One(phrases.Deaf, Random.Shared), language, isReady: true);
                return;
            }

            _mood = Temper.After(_mood, reply.Feels);
            var granted = Temper.Grant(reply.Promise, _mood, _deal);
            _deal = granted == Deal.None ? _deal : granted;
            _arena.SetTemper(_mood, _deal);
            Show();
            await SpeakAsync(says, language, isPaid: true);
        }
        catch (Exception e) when (!app.StoppingToken.IsCancellationRequested)
        {
            Log.Instance.Warning($"The boss of room {app.SessionIdentity.Room} had no answer: {e.Message}");
            await SpeakAsync(Phrases.One(phrases.Deaf, Random.Shared), language, isReady: true);
        }
    }

    private static bool CanTalk(BossMode mode) => IsOpen(mode) || mode == BossMode.Taunts;

    /// <summary>Whether he can call a name out. The check for all ages judges sentences, and a bare name says too little to it.</summary>
    /// <exception cref="UserException">The check failed. A name that nobody could check is not used.</exception>
    private async Task<bool> IsFineNameAsync(string name)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
            limit.CancelAfter(LongestAnswering);
            var judged = await Emerge.Run<NameDraft>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = NameDraft.Guide;
                pass.Command = $"The name: {JsonSerializer.Serialize(name)}";
                pass.ReasoningEffort = ReasoningEffort.Minimal;
            }, limit.Token).AsTask();
            return judged.IsFine;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Checking a name in room {app.SessionIdentity.Room} failed: {e.Message}");
            throw new UserException("The name couldn't be checked. Try again.");
        }
    }

    /// <summary>Whether something is fit for all ages.</summary>
    /// <exception cref="UserException">The check failed twice. What nobody could check is not said.</exception>
    private static async Task<bool> IsForAllAgesAsync(string text)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = text }]).WaitAsync(TimeSpan.FromSeconds(5));
                return Words.IsForAllAges(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"Attempt {attempt} to check something for all ages failed: {e.Message}");

                if (attempt == 2)
                {
                    throw new UserException("This text couldn't be checked. Try again.");
                }
            }
        }
    }
}
