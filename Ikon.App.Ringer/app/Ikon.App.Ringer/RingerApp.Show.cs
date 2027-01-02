using Strokes = System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<int>>;

/// <summary>Runs a game: the answers, the duels, the last table and the points.</summary>
public partial class RingerApp
{
    // The round goes on without an imitation that takes longer than this
    private static readonly TimeSpan LongestDress = TimeSpan.FromSeconds(24);
    private static readonly TimeSpan ShortestDress = TimeSpan.FromSeconds(1.6);
    private static readonly TimeSpan HushTime = TimeSpan.FromSeconds(1.9);
    private static readonly TimeSpan RevealTime = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan LastRevealTime = TimeSpan.FromSeconds(9);
    private static readonly TimeSpan ScoreTime = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);

    /// <summary>Whom the Ringer imitates in a round, and how far it is with it.</summary>
    private sealed record Costumes(int Round, IReadOnlyList<string> Targets, ConcurrentDictionary<string, byte> Pending)
    {
        public HashSet<string> Waiting => [.. Pending.Keys];
    }

    private async Task SitAsync(string name, Strokes face)
    {
        var id = ReactiveScope.UserId;
        name = Rules.Clean(name, Rules.LongestName);
        face = Hand.Even(Rules.Clean(face));

        if (Rules.WhyNotSit(_game.Value, id, name) is { } reason)
        {
            throw new UserException(reason);
        }

        await WhileBusyAsync("sit", async () =>
        {
            var naming = Guard.IsGoodNameAsync(name);
            var isGoodFace = face.Count == 0 || await Guard.IsGoodPictureAsync(face, CancellationToken.None);

            if (!await naming || !isGoodFace)
            {
                throw new UserException(await naming ? "Keep it friendly. Draw another face." : "That name can't be used here. Try another one.");
            }

            Act(g => Rules.WhyNotSit(g, id, name), g => Rules.Sit(g, id, name, face, DateTimeOffset.UtcNow));
            Play(Sound.Pop);
        });
    }

    private Task GreetAsync(string words)
    {
        var id = ReactiveScope.UserId;
        var client = ReactiveScope.ClientId;
        words = Rules.Clean(words, Rules.LongestAnswer);
        return WhileBusyAsync("greet", async () =>
        {
            if (!words.Any(char.IsLetterOrDigit))
            {
                throw new UserException("Write a line first.");
            }

            await CheckOwnWordsAsync(words);
            Change(g => g.Phase == Phase.Lobby ? Rules.Learn(g, id, new Sample(Kind.Write, "", Answer.Of(words))) : g);
            _draft.SetFor(client, "");
            Play(Sound.Pop);
        });
    }

    private static async Task CheckOwnWordsAsync(string words)
    {
        if (!await Guard.IsFriendlyAsync(words))
        {
            throw new UserException("Keep it friendly. Try something else.");
        }
    }

    private Task AnswerAsync(string words)
    {
        words = Rules.Clean(words, Rules.LongestAnswer);
        return GiveAsync(Answer.Of(_game.Value.Question?.Kind == Kind.Say ? Habits.Spoken(words) : words), () => CheckOwnWordsAsync(words));
    }

    private Task DrawAsync(Strokes ink)
    {
        ink = Hand.Even(Rules.Clean(ink));
        return GiveAsync(Answer.Of(ink), async () =>
        {
            if (!await Guard.IsGoodPictureAsync(ink, CancellationToken.None))
            {
                throw new UserException("Keep it friendly. Draw something else.");
            }
        });
    }

    private Task GiveAsync(Answer answer, Func<Task> check)
    {
        var id = ReactiveScope.UserId;
        var client = ReactiveScope.ClientId;
        var round = _game.Value.Round;

        string? WhyNot(Game game) => game.Round != round ? "Time is up for this one." : Rules.WhyNotAnswer(game, id, answer);

        if (WhyNot(_game.Value) is { } reason)
        {
            throw new UserException(reason);
        }

        return WhileBusyAsync("answer", async () =>
        {
            await check();
            Act(WhyNot, g => Rules.Give(g, id, answer));
            _draft.SetFor(client, "");
            Play(Sound.Pop);
        });
    }

    /// <summary>Takes a question for a later round. People write them while they wait for the others.</summary>
    private Task AskAsync(string words)
    {
        var id = ReactiveScope.UserId;
        var client = ReactiveScope.ClientId;
        words = Rules.Clean(words, Rules.LongestQuestion);

        if (Rules.WhyNotAsk(_game.Value, words) is { } reason)
        {
            throw new UserException(reason);
        }

        return WhileBusyAsync("ask", async () =>
        {
            if (!await Guard.IsGoodQuestionAsync(words, CancellationToken.None))
            {
                throw new UserException("That question can't be used. Make it silly and harmless, and not about anybody here.");
            }

            var question = new Question(NewId(), Kind.Write, words, _game.Value.Find(id)?.Name ?? "");
            Act(g => g.Find(id) == null ? "Sit down first." : Rules.WhyNotAsk(g, words), g => Rules.Ask(g, question));
            _questionDraft.SetFor(client, "");
        });
    }

    private void Approve() => Change(g => Rules.Approve(g, ReactiveScope.UserId));

    private void Throw() => Change(g => Rules.Throw(g, ReactiveScope.UserId, DateTimeOffset.UtcNow));

    /// <summary>A guess on the first page is answered at once. In a game everybody's guesses are shown together.</summary>
    private async Task GuessAsync(int side)
    {
        var id = ReactiveScope.UserId;
        var game = Act(g => Rules.WhyNotGuess(g, id, side), g => Rules.Guess(g, id, side));

        if (game.Phase != Phase.Open)
        {
            return;
        }

        Change(g => g with { Beat = Beat.Hush });
        Play(Sound.Drumroll);
        await Task.Delay(HushTime);
        game = Change(g => g.Phase == Phase.Open ? Rules.Reveal(g) : g);

        if (game.Phase == Phase.Open)
        {
            var isFooled = game.Duel!.Fooled > 0;
            Say(isFooled ? Sound.Fooled : Sound.Caught, isFooled ? "fooledAll" : "caught");
        }
    }

    private void AnotherReady() => Change(g => g.Phase == Phase.Open && g.Beat == Beat.Reveal ? g with { DuelIndex = (g.DuelIndex + 1) % g.Duels.Count, Beat = Beat.Guess, Duels = [.. g.Duels.Select(d => d with { Guesses = new Dictionary<string, int>(), IsRealFirst = Coin() })] } : g);

    private void Hunch(int seat)
    {
        var id = ReactiveScope.UserId;
        Act(g => Rules.WhyNotHunch(g, id, seat), g => Rules.Hunch(g, id, seat));
    }

    private async Task StartAsync()
    {
        OnlyHost();
        var id = ReactiveScope.UserId;

        // It may have been counted on another table meanwhile
        await _used.LoadForAsync(id);
        CancellationToken stop;

        lock (_gate)
        {
            // The characters write in English, so at their table everything is in English
            var hasCharacters = _game.Value.People.Count < Rules.FewestPeople;
            var language = hasCharacters ? "en" : _language.Value;
            var characters = _library.Writers.Select(w => w.ToPlayer()).ToArray();
            Random.Shared.Shuffle(characters);
            var used = _used.ValueFor(id) ?? new Used(0, 0);
            var today = new Allowance(DateOnly.FromDayNumber(used.Day), used.Games).On(DateOnly.FromDateTime(DateTime.UtcNow));
            Act(g => Rules.WhyNotStart(g) ?? today.WhyNotGame(), g => Rules.Start(g, characters, _library.Pick(Rules.RoundsFor(g.People), hasCharacters ? [] : g.Waiting, g.Asked, language, Random.Shared)) with { Waiting = hasCharacters ? g.Waiting : [] });
            _used.SetFor(id, new Used(today.Day.DayNumber, today.Games + 1));
            stop = EndRun();
        }

        // RunAsync catches what goes wrong itself
        _ = Task.Run(() => RunAsync(stop));
    }

    private void Speak(string code)
    {
        OnlyHost();
        _language.Value = Languages.Find(code).Code;
    }

    private void Again()
    {
        OnlyHost();

        lock (_gate)
        {
            EndRun();
            Change(g => Rules.Again(g, Present()));
        }
    }

    private void Skip()
    {
        OnlyHost();

        lock (_gate)
        {
            try
            {
                _part.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // It ended by itself at the same moment
            }
        }
    }

    private async Task RunAsync(CancellationToken stop)
    {
        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(25), "running a game");
            Say(Sound.Start, "start");

            // Drawing takes longest, so it begins rounds ahead from the faces
            var drawing = _game.Value.Questions.ToList().FindIndex(q => q.Kind == Kind.Draw);
            var drawn = drawing > 0 ? PutOn(drawing, stop) : null;

            while (_game.Value.Phase != Phase.Final)
            {
                await RoundAsync(drawn?.Round == _game.Value.Round ? drawn : PutOn(_game.Value.Round, stop), stop);
                var game = _game.Value;

                if (!game.IsLastRound)
                {
                    Change(stop, g => g with { Phase = Phase.Score, Ends = null });
                    Play(Sound.Whoosh);
                    await SkippableAsync(stop, part => Task.Delay(ScoreTime, part));
                }

                Change(stop, Rules.Next);
            }

            Say(Sound.Tada, Rules.DoesRingerWin(_game.Value) ? "wins" : "loses");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Somebody began another game, or everybody left
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The game in room {app.SessionIdentity.Room} stopped: {e}");

            lock (_gate)
            {
                if (!stop.IsCancellationRequested)
                {
                    Change(g => g with { Phase = Phase.Final, Ends = null });
                }
            }
        }
    }

    /// <summary>Begins the imitations of a round while people are still writing.</summary>
    private Costumes PutOn(int round, CancellationToken stop)
    {
        var game = _game.Value with { Round = round };
        var targets = Rules.Targets(game, Present(), Random.Shared);
        var costumes = new Costumes(round, targets, new ConcurrentDictionary<string, byte>(targets.Select(t => new KeyValuePair<string, byte>(t, 0))));

        foreach (var target in targets.Select(id => game.Find(id)!))
        {
            // ForgeAsync catches what goes wrong itself
            _ = Task.Run(() => ForgeAsync(costumes, game.Questions[round], target, stop));
        }

        return costumes;
    }

    private async Task ForgeAsync(Costumes costumes, Question question, Player target, CancellationToken stop)
    {
        try
        {
            var clock = Stopwatch.StartNew();
            IReadOnlyList<Answer> drafts = [];

            if (question.Kind == Kind.Draw)
            {
                var ink = await Forger.DrawAsync(question.Text, target, stop);

                if (ink.Count > 0 && await Guard.IsGoodPictureAsync(ink, stop))
                {
                    drafts = [Answer.Of(ink)];
                }
            }
            else
            {
                var lines = await Forger.WriteAsync(question.Text, question.Kind, target.Samples, stop);
                drafts = [.. (await Guard.AllowAsync(question.Text, lines, stop)).Select(Answer.Of)];
            }

            // A drawing can be ready before its round has begun
            await UntilAsync(() => _game.Value.Round >= costumes.Round, TimeSpan.FromMinutes(10), stop);
            Change(stop, g => Rules.Forge(g, costumes.Round, new Forgery(target.Id, drafts, question.Kind == Kind.Draw ? Rules.DrawingsOf(target).Count : target.Samples.Count(s => !s.Answer.IsDrawing))));
            Log.Instance.Debug($"Room {app.SessionIdentity.Room}: {drafts.Count} drafts for round {costumes.Round + 1} after {clock.Elapsed.TotalSeconds:0.0} s");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The game it was for is over
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Room {app.SessionIdentity.Room} goes on without an imitation in round {costumes.Round + 1}: {e.Message}");
        }
        finally
        {
            costumes.Pending.TryRemove(target.Id, out _);
        }
    }

    private async Task RoundAsync(Costumes costumes, CancellationToken stop)
    {
        var question = _game.Value.Question!;
        var guest = question.Kind == Kind.Table ? ForgeGuestAsync(question, stop) : null;
        Change(stop, g => g with { Ends = DateTimeOffset.UtcNow.AddSeconds(Rules.SecondsFor(question.Kind)) });

        if (question.Kind == Kind.Table)
        {
            Say(Sound.Ding, "table");
        }
        else if (question.By.Length == 0 && _game.Value.Round > 0)
        {
            ReadAloudAsync(question, stop).ObserveInBackground();
        }

        CharactersAsync(stop).ObserveInBackground();
        await SkippableAsync(stop, async part =>
        {
            while (DateTimeOffset.UtcNow < _game.Value.Ends && !Rules.IsEveryoneIn(_game.Value, Present()))
            {
                ShowReviews(costumes, stop);
                await Task.Delay(Tick, part);
            }
        });

        Change(stop, g => g with { Phase = Phase.Dress, Ends = null });

        if (guest != null)
        {
            Play(Sound.Drumroll);
            await TableAsync(await guest, stop);
            return;
        }

        Say(Sound.Whoosh, "dress");
        var clock = Stopwatch.StartNew();
        await SkippableAsync(stop, async part =>
        {
            while (clock.Elapsed < LongestDress && (clock.Elapsed < ShortestDress || !Rules.IsDressed(_game.Value, costumes.Targets, Present(), costumes.Waiting, DateTimeOffset.UtcNow)))
            {
                ShowReviews(costumes, stop);
                await Task.Delay(Tick, part);
            }
        });

        var game = Change(stop, g => Rules.Pair(g, Rules.Ready(g, costumes.Targets, DateTimeOffset.UtcNow), Coin));

        for (var i = 0; i < game.Duels.Count; i++)
        {
            await DuelAsync(i, stop);
        }
    }

    private void ShowReviews(Costumes costumes, CancellationToken stop)
    {
        var present = Present();

        foreach (var id in costumes.Targets.Where(id => present.Contains(id) && Rules.ReviewOf(_game.Value, id) is { SeenAt: null }))
        {
            Change(stop, g => Rules.See(g, id, DateTimeOffset.UtcNow));
        }
    }

    private async Task DuelAsync(int index, CancellationToken stop)
    {
        var game = Change(stop, g => Rules.ShowDuel(g, index, DateTimeOffset.UtcNow.AddSeconds(Rules.GuessSeconds)));
        var duel = game.Duel!;
        Play(Sound.Ding);

        // What the character can go by is what was written before this answer
        var before = game.Find(duel.Who)!.Samples.SkipLast(1).ToList();
        CharactersDoAsync(game.Players.Where(p => p.Id != duel.Who), (p, g) => Rules.Guess(g, p.Id, Detective.Guess(duel, before, Random.Shared)), 2, 7, stop).ObserveInBackground();
        await SkippableAsync(stop, async part =>
        {
            while (DateTimeOffset.UtcNow < _game.Value.Ends && !Rules.HasEveryoneGuessed(_game.Value, Present()))
            {
                await Task.Delay(Tick, part);
            }

            // Long enough to see one's own guess land
            await Task.Delay(500, part);
        });

        Change(stop, g => g with { Beat = Beat.Hush, Ends = null });
        Play(Sound.Drumroll);
        await Task.Delay(HushTime, stop);
        duel = Change(stop, Rules.Reveal).Duel!;
        React(duel.Fooled, duel.Guesses.Count);
        await SkippableAsync(stop, part => Task.Delay(RevealTime, part));
    }

    /// <summary>The Ringer's own words about how it went.</summary>
    private void React(int fooled, int guesses)
    {
        if (guesses == 0)
        {
            Play(Sound.Whoosh);
        }
        else
        {
            Say(fooled == 0 ? Sound.Caught : Sound.Fooled, fooled == 0 ? "caught" : fooled == guesses ? "fooledAll" : "fooledSome");
        }
    }

    /// <summary>The Ringer's own answer for the last table. Null when it has none that may be shown.</summary>
    private async Task<Answer?> ForgeGuestAsync(Question question, CancellationToken stop)
    {
        try
        {
            var game = _game.Value;
            var lines = await Forger.WriteAsGuestAsync(question.Text, [.. game.Players.Select(p => p.Samples).Where(s => s.Any(l => l.Answer.Text.Length > 0))], stop);
            var drafts = await Guard.AllowAsync(question.Text, lines, stop);

            // The answers are not in yet, so the choice between drafts is left to chance
            return drafts.Count == 0 ? null : Answer.Of(drafts[Random.Shared.Next(drafts.Count)]);
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            Log.Instance.Warning($"The Ringer has no answer for the last table in room {app.SessionIdentity.Room}: {e.Message}");
            return null;
        }
    }

    private async Task TableAsync(Answer? ringers, CancellationToken stop)
    {
        if (ringers == null || _game.Value.Answers.Count < 2)
        {
            return;
        }

        await Task.Delay(ShortestDress, stop);
        var game = Change(stop, g => Rules.Seat(g, ringers, Random.Shared, DateTimeOffset.UtcNow.AddSeconds(Rules.TableSeconds)));
        Play(Sound.Ding);
        CharactersDoAsync(game.Players, (p, g) => Rules.Hunch(g, p.Id, Detective.Hunch(g, p.Id, Random.Shared)), 4, 12, stop).ObserveInBackground();
        await SkippableAsync(stop, async part =>
        {
            while (DateTimeOffset.UtcNow < _game.Value.Ends && !Rules.HasEveryoneHunched(_game.Value, Present()))
            {
                await Task.Delay(Tick, part);
            }

            await Task.Delay(500, part);
        });

        Change(stop, g => g with { Beat = Beat.Hush, Ends = null });
        Play(Sound.Drumroll);
        await Task.Delay(HushTime, stop);
        game = Change(stop, Rules.RevealTable);
        React(game.Hunches.Count(h => game.Seats[h.Value].Who.Length > 0), game.Hunches.Count);
        await SkippableAsync(stop, part => Task.Delay(LastRevealTime, part));
    }

    /// <summary>The characters send in what they have ready for this question.</summary>
    private Task CharactersAsync(CancellationToken stop)
    {
        var question = _game.Value.Question!;
        return CharactersDoAsync(_game.Value.Players, (p, g) =>
            g.Round == _game.Value.Round && g.Question?.Id == question.Id && _library.Writers.First(w => w.Seat == p.Id).Answers.TryGetValue(question.Id, out var words)
                ? Rules.Give(g, p.Id, Answer.Of(question.Kind == Kind.Say ? Habits.Spoken(words) : words))
                : g, 4, 11, stop);
    }

    private Task CharactersDoAsync(IEnumerable<Player> players, Func<Player, Game, Game> act, int soonest, int latest, CancellationToken stop) =>
        Task.WhenAll(players.Where(p => p.IsMadeUp).Select(async p =>
        {
            await Task.Delay(TimeSpan.FromSeconds(soonest + (Random.Shared.NextDouble() * (latest - soonest))), stop);
            Change(stop, g => act(p, g));
        }));

    private async Task SkippableAsync(CancellationToken stop, Func<CancellationToken, Task> run)
    {
        using var part = CancellationTokenSource.CreateLinkedTokenSource(stop);

        lock (_gate)
        {
            _part = part;
        }

        try
        {
            await run(part.Token);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            // The host skipped this part
        }
    }

    /// <summary>Returns when it is so, or when the time is up.</summary>
    private static async Task UntilAsync(Func<bool> isSo, TimeSpan longest, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew();

        while (!isSo() && clock.Elapsed < longest)
        {
            await Task.Delay(Tick, stop);
        }
    }
}
