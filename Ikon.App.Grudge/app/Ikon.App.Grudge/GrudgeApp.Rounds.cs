/// <summary>The rounds: the arena runs here, and after each round the boss comes back with something he has learned.</summary>
public partial class GrudgeApp
{
    // After each round he wins, his health is multiplied by this, down to Easiest, so that everybody can beat him in the end
    private const double EasierBy = 0.93;
    private const double Easiest = 0.6;

    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(1.0 / Mover.Rate);

    // The replay and the results are on the screen for at least this long
    private static readonly TimeSpan Break = TimeSpan.FromSeconds(11);
    private static readonly TimeSpan LongestPlanning = TimeSpan.FromSeconds(9);

    // People want to fight again, so he can't talk for ever
    private static readonly TimeSpan LongestTaunt = TimeSpan.FromSeconds(8);

    // A fight that everybody has left waits this long for them
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(12);

    private bool _isRoundPaid;
    private DateTimeOffset _begunAt = DateTimeOffset.UtcNow;
    private bool _isFinishing;
    private DateTimeOffset? _desertedAt;
    private BossMode _shownMode;

    private async Task RunArenaAsync()
    {
        using var timer = new PeriodicTimer(Beat);

        while (await timer.WaitForNextTickAsync(app.StoppingToken))
        {
            try
            {
                await RunAsync(DateTimeOffset.UtcNow);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log.Instance.Error($"The arena of room {app.SessionIdentity.Room} missed a beat: {e}");
            }
        }
    }

    private async Task RunAsync(DateTimeOffset now)
    {
        if (_arena.Advance(now) is not { } progress)
        {
            return;
        }

        if (progress.State is { } state && app.Clients.Count > 0)
        {
            await app.SendMessageAsync(state, [.. app.Clients.Select(c => c.SessionId)]);
        }

        foreach (var news in progress.News)
        {
            Tell(news);
        }

        var mode = _arena.Boss.Mode;

        // The pages see the steps of a fight for themselves
        if (IsOpen(mode) != IsOpen(_shownMode) || mode is BossMode.Taunts || _shownMode is BossMode.Taunts)
        {
            if (mode != _shownMode)
            {
                Show();
            }
        }

        _shownMode = mode;
        _desertedAt = progress.IsDeserted ? _desertedAt ?? now : null;

        if (_desertedAt is { } since && now - since > Patience)
        {
            _desertedAt = null;
            _arena.Prepare(_stand.Value.Plan, EaseAfter(_stand.Value.Rounds));
            Show();
        }
    }

    private static bool IsOpen(BossMode mode) => mode is BossMode.Preens or BossMode.Beaten or BossMode.Gloats;

    private void Tell(Happening news)
    {
        switch (news.Kind)
        {
            case HappeningKind.Began:
                _result.Value = null;
                (_begunAt, _isRoundPaid) = (DateTimeOffset.UtcNow, false);
                PayForRoundAsync(news.Seat).ObserveInBackground();
                SayAsync(news.Seat, phrases => [Phrases.One(phrases.Began, Random.Shared)], isReady: true).ObserveInBackground();
                break;

            case HappeningKind.Learned when news.Habit is { } habit:
                SayAsync(news.Seat, phrases => [phrases.Fact(habit, Random.Shared), phrases.Threat(habit.Kind, Random.Shared)]).ObserveInBackground();
                break;

            case HappeningKind.Learned:
                SayAsync(news.Seat, phrases => [Phrases.One(phrases.Nothing, Random.Shared)], isReady: true).ObserveInBackground();
                break;

            case HappeningKind.Won or HappeningKind.Lost when !_isFinishing:
                _isFinishing = true;
                Task.Run(() => FinishAsync(news.Kind == HappeningKind.Won)).ObserveInBackground();
                break;
        }
    }

    /// <summary>The first who has some of today's share left pays for his voice and his next form, beginning with the one who threw first.</summary>
    private async Task PayForRoundAsync(int first)
    {
        try
        {
            string? reason = null;
            var persons = _arena.People.Where(p => p.Client > 0).OrderByDescending(p => p.Seat == first).ToList();

            foreach (var person in persons.DistinctBy(p => p.UserId))
            {
                reason = await WhyNotAsync(person.UserId, Costly.Round);

                if (reason == null)
                {
                    _isRoundPaid = true;
                    return;
                }
            }

            foreach (var person in persons)
            {
                _problem.SetFor(person.Client, reason);
            }
        }
        catch (Exception e)
        {
            // He writes in this round, and his next form comes from the kit
            Log.Instance.Warning($"Nobody could be asked to pay for a round in room {app.SessionIdentity.Room}: {e.Message}");
        }
    }

    private static double EaseAfter(int rounds) => Math.Max(Easiest, Math.Pow(EasierBy, rounds));

    /// <summary>Takes the boss from the database, because other arenas fight the boss of the world too.</summary>
    private async Task OpenRoundAsync()
    {
        try
        {
            var (no, plan, rounds) = await CurrentFormAsync();
            _stand.Update(s => s with { No = no, Plan = plan, Rounds = rounds });
        }
        catch (Exception e)
        {
            // He goes on as he was
            Log.Instance.Error($"The boss of room {app.SessionIdentity.Room} could not be read: {e}");
        }

        _arena.Prepare(_stand.Value.Plan, EaseAfter(_stand.Value.Rounds));
        _arena.SetTemper(_mood, _deal);
        Show();
    }

    private async Task FinishAsync(bool isWon)
    {
        var isOpen = false;

        try
        {
            var breakUntil = DateTimeOffset.UtcNow + Break;
            var (last, begunAt) = (_stand.Value, _begunAt);
            var people = _arena.People.Where(p => p.Tally.Throws > 0).OrderByDescending(p => p.Damage).ToList();
            var persons = people.Where(p => p.Client > 0).ToList();
            var habits = Habits.Find([.. people.Select(p => (p.Name, p.Tally))]);
            (_mood, _deal) = (0, Deal.None);
            _talks.Clear();
            _result.Value = new Result(isWon, last.No, last.Plan.Title, _arena.Boss.Seconds, people, null, habits);
            Show();
            var farewell = SayAsync(persons.FirstOrDefault()?.Seat ?? -1, phrases => [Phrases.One(isWon ? phrases.Beaten : phrases.Won, Random.Shared)], isReady: true);
            var language = LanguageOf(PersonFor(PlanRules.ToAnswer(habits).FirstOrDefault(), people));
            var (next, boast) = await PlanAsync(last, isWon, habits, people, language);

            try
            {
                if (isWon)
                {
                    var card = await SaveWinAsync(last.No, next);

                    foreach (var person in persons)
                    {
                        await _keeping.SaveAsync(person.UserId, begunAt, () => SaveWinnerAsync(last.No, person.UserId, person.Damage));
                    }

                    _result.Update(r => r == null ? null : r with { CardId = card });
                }
                else
                {
                    await SaveLossAsync(last.No, next);
                }

                await KeepHabitsAsync(persons, begunAt);
            }
            catch (Exception e)
            {
                Log.Instance.Error($"The end of form {last.No} in room {app.SessionIdentity.Room} was not kept: {e}");
                _stand.Update(s => s with { No = isWon ? last.No + 1 : last.No, Plan = next, Rounds = isWon ? 0 : last.Rounds + 1 });
            }

            await farewell;
            var wait = breakUntil - DateTimeOffset.UtcNow;

            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, app.StoppingToken);
            }

            var spokenTo = PersonFor(PlanRules.ToAnswer(habits).FirstOrDefault(), people)?.Seat ?? -1;
            _arena.LetHimSpeak(true, spokenTo);
            await OpenRoundAsync();
            isOpen = true;
            await Task.WhenAny(TauntAsync(habits, people, boast), Task.Delay(LongestTaunt, app.StoppingToken));
        }
        catch (Exception e) when (!app.StoppingToken.IsCancellationRequested)
        {
            Log.Instance.Error($"A round in room {app.SessionIdentity.Room} did not end as it should, and the next one begins all the same: {e}");
        }
        finally
        {
            try
            {
                if (!isOpen)
                {
                    await OpenRoundAsync();
                }
            }
            finally
            {
                // Without these two no round could ever end again
                _arena.LetHimSpeak(false);
                _isFinishing = false;
            }
        }
    }

    /// <summary>He says what he has seen, with the true numbers, and boasts what he will do about it.</summary>
    private async Task TauntAsync(IReadOnlyList<Habit> habits, IReadOnlyList<Arena.Person> people, string? boast)
    {
        var habit = PlanRules.ToAnswer(habits).FirstOrDefault();
        await SayAsync(PersonFor(habit, people)?.Seat ?? -1, phrases => habit == null
            ? [Phrases.One(phrases.Nothing, Random.Shared)]
            : [phrases.Fact(habit, Random.Shared), boast ?? phrases.Threat(habit.Kind, Random.Shared)]);
    }

    private static Arena.Person? PersonFor(Habit? habit, IReadOnlyList<Arena.Person> people) => people.FirstOrDefault(p => p.Name == habit?.Name);

    /// <summary>Plans the next form from what people did. An AI chooses from the kit, the rules make it fair, and computer fighters have to beat it.</summary>
    private async Task<(Plan Plan, string? Boast)> PlanAsync(Stand last, bool isWon, IReadOnlyList<Habit> habits, IReadOnlyList<Arena.Person> people, Language language)
    {
        var form = isWon ? last.No + 1 : last.No;
        var ready = Planner.Ready(habits, form + last.Rounds);
        var (plan, boast) = (ready, (string?)null);

        if (_isRoundPaid)
        {
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(app.StoppingToken);
                limit.CancelAfter(LongestPlanning);
                var draft = await Emerge.Run<FormDraft>(LLMModel.Gemini38Flash, pass =>
                {
                    pass.SystemPrompt = FormDraft.Guide;
                    pass.Command = $"""
                        He was {(isWon ? "beaten" : "not beaten")} as "Duke Pomade, {last.Plan.Title}", with {last.Plan.Look.Hair} hair in {last.Plan.Look.Color}.
                        What he has in mind for his looks: {Other(last.Plan.Look.Hair)} hair in {Other(last.Plan.Look.Color)}, and {Other(last.Plan.Look.Wears)}.
                        His moves were: {string.Join(", ", last.Plan.Moves.Select(m => $"{m.Kind} {m.Side} at {m.Aim}"))}.

                        Counted habits, the strongest first:
                        {(habits.Count == 0 ? "None. Surprise them." : string.Join("\n", PlanRules.ToAnswer(habits).Select(h => (h with { Name = h.Name == null ? null : "Somebody", Friend = "the same friend" }).Text)))}

                        Write the boast in {language.English}.
                        """;
                    pass.ReasoningEffort = ReasoningEffort.Low;
                }, limit.Token).AsTask();
                var drafted = draft.ToPlan(habits);
                // The moves can be used even when the words cannot be checked
                plan = drafted with { Title = ready.Title };
                var line = draft.Boast.Trim();
                var isFine = await IsForAllAgesAsync($"{drafted.Title}. {line}");
                boast = isFine && Words.IsBoast(line, people.Select(p => p.Name)) ? line : null;
                plan = isFine ? drafted : plan;
            }
            catch (Exception e) when (!app.StoppingToken.IsCancellationRequested)
            {
                // The form from the kit answers the same habits
                Log.Instance.Warning($"No plan came for form {form} in room {app.SessionIdentity.Room}: {e.Message}");
            }
        }

        var fair = await Task.Run(() => Trial.Prove(plan, habits) ?? Trial.Prove(ready, habits)) ?? last.Plan;
        // The same form keeps its name and its looks until it is beaten
        return (isWon ? fair : fair with { Title = last.Plan.Title, Look = last.Plan.Look }, boast);
    }

    /// <summary>A model that is left to choose takes the same looks every time.</summary>
    private static T Other<T>(T last) where T : struct, Enum
    {
        var others = Enum.GetValues<T>().Where(one => !one.Equals(last)).ToArray();
        return others[Random.Shared.Next(others.Length)];
    }

    /// <summary>Remembers what each person did, for the day they come back.</summary>
    private async Task KeepHabitsAsync(IReadOnlyList<Arena.Person> persons, DateTimeOffset begunAt)
    {
        foreach (var person in persons)
        {
            await _keeping.SaveAsync(person.UserId, begunAt, async () =>
            {
                var all = await FindTallyAsync(person.UserId) ?? new Tally();
                all.Add(person.Tally);
                // The list of friends somebody helped holds the friends' names, so it is not kept
                all.Helps.Clear();
                await SaveTallyAsync(person.UserId, all);
            });
        }
    }
}
