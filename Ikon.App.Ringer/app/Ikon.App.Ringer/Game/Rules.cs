using StringInfo = System.Globalization.StringInfo;

/// <summary>The rules of the game. Each takes a game and gives the next one, and none knows about screens, voices or AI.</summary>
public static partial class Rules
{
    public const int MostPlayers = 8;

    /// <summary>With fewer people than this, made-up characters fill the table.</summary>
    public const int FewestPeople = 3;
    public const int SeatsWithCharacters = 5;
    public const int LongestAnswer = 160;
    public const int LongestName = 12;
    public const int LongestQuestion = 90;
    public const int MostWaiting = 4;
    public const int MostStrokes = 60;
    public const int MostPoints = 3000;

    public const int WriteSeconds = 50;
    public const int DrawSeconds = 60;
    public const int GuessSeconds = 20;
    public const int TableSeconds = 40;

    /// <summary>How long a person has to throw away an imitation of themselves.</summary>
    public const int ReviewSeconds = 9;

    public const int PointsForGuess = 100;

    /// <summary>For a person whom nobody could tell from the machine. Fewer fooled friends give a part of it.</summary>
    public const int PointsForBluff = 200;

    /// <summary>For the Ringer when everybody takes its answer for the real one.</summary>
    public const int PointsForRinger = 100;

    /// <summary>For a person whom somebody takes for the machine in the last round, each time.</summary>
    public const int PointsForMistaken = 50;

    /// <summary>Nobody draws when nobody has drawn a face, because the Ringer would have no hand to copy.</summary>
    public static IReadOnlyList<Kind> RoundsFor(IReadOnlyList<Player> people)
    {
        var second = people.Any(p => DrawingsOf(p).Count > 0) ? Kind.Draw : Kind.Write;
        return people.Count < FewestPeople ? [Kind.Write, second, Kind.Write, Kind.Table] : [Kind.Write, second, Kind.Write, Kind.Say, Kind.Table];
    }

    public static int SecondsFor(Kind kind) => kind == Kind.Draw ? DrawSeconds : WriteSeconds;

    /// <summary>Two in a round, so that everybody's turn comes. The last round has a table instead.</summary>
    public static int DuelsFor(Game game) => game.Question?.Kind == Kind.Table ? 0 : 2;

    public static string? WhyNotSit(Game game, string id, string name) =>
        game.Find(id) != null ? "You are at the table already." :
        !name.Any(char.IsLetterOrDigit) ? "Write your name first." :
        game.Players.Count(p => !p.IsMadeUp) >= MostPlayers ? $"The table is full: {MostPlayers} people. You can still watch." : null;

    public static Game Sit(Game game, string id, string name, IReadOnlyList<IReadOnlyList<int>> face, DateTimeOffset at = default)
    {
        if (WhyNotSit(game, id, name) != null)
        {
            return game;
        }

        // A character gives up the chair in the lobby. In the middle of a game nobody disappears
        var players = game.Phase is Phase.Open or Phase.Lobby ? [.. game.Players.Where(p => !p.IsMadeUp)] : game.Players;
        var color = Enumerable.Range(0, Look.Inks.Count).First(c => players.All(p => p.Color != c) || players.Count >= Look.Inks.Count);
        return game with { Players = [.. players, new Player(id, FreeName(players, name), color, face) { SatAt = at }] };
    }

    public static Game Leave(Game game, string id) => game.Phase is Phase.Open or Phase.Lobby ? game with { Players = [.. game.Players.Where(p => p.Id != id)] } : game;

    /// <summary>Keeps what somebody wrote, so that the Ringer can read it.</summary>
    public static Game Learn(Game game, string id, Sample sample) => Change(game, id, p => p with { Samples = [.. p.Samples, sample] });

    public static string? WhyNotStart(Game game) =>
        game.Phase != Phase.Lobby ? "The game is on already." :
        game.People.Count == 0 ? "Somebody has to sit down first." : null;

    /// <param name="characters">Who fills the empty chairs. They come only when there are too few people.</param>
    public static Game Start(Game game, IReadOnlyList<Player> characters, IReadOnlyList<Question> questions)
    {
        var free = game.People.Count < FewestPeople ? SeatsWithCharacters - game.People.Count : 0;
        var people = game.People.Select(p => p with { Score = 0, Gained = 0, Fooled = 0, Judged = 0 }).ToList();
        var colors = Enumerable.Range(0, Look.Inks.Count).Where(c => people.All(p => p.Color != c)).ToList();
        return Open(game with
        {
            Players = [.. people, .. characters.Take(free).Select((c, i) => c with { Color = colors[i], Name = FreeName(people, c.Name) })],
            Questions = questions,
            Asked = [.. game.Asked, .. questions.Select(q => q.Id)],
            Past = [],
            RingerScore = 0,
            RingerGained = 0,
        }, 0);
    }

    public static Game Next(Game game) => game.IsLastRound ? game with { Phase = Phase.Final, Ends = null } : Open(game, game.Round + 1);

    /// <summary>The same people play again. The Ringer still remembers how they write.</summary>
    /// <param name="here">Who has a page open. Those who left are not in the next game.</param>
    public static Game Again(Game game, IReadOnlySet<string> here) => new()
    {
        Phase = Phase.Lobby,
        Players = [.. game.People.Where(p => here.Contains(p.Id)).Select(p => p with { Score = 0, Gained = 0 })],
        Asked = game.Asked,
        Waiting = game.Waiting,
    };

    public static bool IsPlaying(Game game) => game.Phase is not (Phase.Open or Phase.Lobby);

    /// <summary>Forgets a person and everything they wrote. Their lines are in the riddles of a game that is on, so that game ends and the others are back in the lobby.</summary>
    public static Game Erase(Game game, string id, IReadOnlySet<string> here)
    {
        if (game.Find(id) is not { } person)
        {
            return game;
        }

        var left = (IsPlaying(game) ? Again(game, here) : game) with { Waiting = [.. game.Waiting.Where(q => q.By != person.Name)] };
        return left with
        {
            Players = [.. left.Players.Where(p => p.Id != id).Select(p => p with { Samples = [.. p.Samples.Select(s => s.By == person.Name ? s with { Question = "", By = "" } : s)] })],
        };
    }

    /// <summary>
    /// A person's own duel that fooled the most, for their card. A card holds nothing by anybody else, so it is never one with a friend's question.
    /// </summary>
    public static Duel? BestOf(Game game, string id) =>
        game.AllDuels.Where(d => d.Who == id && d.Question.By.Length == 0).MaxBy(d => d.Guesses.Count == 0 ? 0 : (double)d.Fooled / d.Guesses.Count);

    public static string? WhyNotAnswer(Game game, string id, Answer answer) =>
        game.Phase != Phase.Write ? "Time is up for this one." :
        game.Find(id) == null ? "Sit down first." :
        game.Answers.ContainsKey(id) ? "Your answer is in." :
        game.Question!.Kind == Kind.Draw != answer.IsDrawing ? "That is not what was asked." :
        !answer.IsDrawing && !answer.Text.Any(IsSaying) ? "Write something first." : null;

    public static Game Give(Game game, string id, Answer answer) => WhyNotAnswer(game, id, answer) != null ? game : Learn(game with
    {
        Answers = new Dictionary<string, Answer>(game.Answers) { [id] = answer },
    }, id, new Sample(game.Question!.Kind, game.Question.Text, answer) { By = game.Question.By });

    /// <summary>Characters don't draw, so nobody waits for them in that round.</summary>
    /// <param name="here">Who has a page open. Nobody waits for those who left.</param>
    public static bool IsEveryoneIn(Game game, IReadOnlySet<string> here) =>
        game.Answers.Count > 0 && game.Players.All(p => game.Answers.ContainsKey(p.Id) || (p.IsMadeUp ? game.Question!.Kind == Kind.Draw : !here.Contains(p.Id)));

    /// <summary>
    /// Whom the Ringer imitates, and somebody more in case one of them doesn't answer. It takes those who have been imitated least, and people before
    /// characters. It can only be somebody it has read or whose drawing it has seen.
    /// </summary>
    public static IReadOnlyList<string> Targets(Game game, IReadOnlySet<string> here, Random random)
    {
        if (DuelsFor(game) is not (> 0 and var duels))
        {
            return [];
        }

        var isDrawing = game.Question!.Kind == Kind.Draw;
        return [.. game.Players
            .Where(p => p.IsMadeUp ? !isDrawing : here.Contains(p.Id))
            .Where(p => isDrawing ? DrawingsOf(p).Count > 0 : p.Samples.Any(s => !s.Answer.IsDrawing))
            .OrderBy(p => game.AllDuels.Count(d => d.Who == p.Id))
            .ThenBy(p => p.IsMadeUp)
            .ThenBy(_ => random.Next())
            .Take(duels + 1)
            .Select(p => p.Id)];
    }

    /// <summary>Everything a person has drawn here, their own face first.</summary>
    public static IReadOnlyList<IReadOnlyList<IReadOnlyList<int>>> DrawingsOf(Player player) =>
        [.. (player.Face.Count > 0 ? new[] { player.Face } : []), .. player.Samples.Where(s => s.Answer.IsDrawing).Select(s => s.Answer.Ink)];

    /// <summary>An imitation is ready. It is dropped when it came too late.</summary>
    public static Game Forge(Game game, int round, Forgery forgery) =>
        game.Round != round || game.Phase is not (Phase.Write or Phase.Dress) || forgery.Drafts.Count == 0 ? game : Put(game, forgery);

    /// <summary>The person has the imitation on their page now. A person answers first, so that it can't change what they write.</summary>
    public static Game See(Game game, string id, DateTimeOffset now) =>
        ReviewOf(game, id) is { SeenAt: null } forgery ? Put(game, forgery with { SeenAt = now }) : game;

    /// <summary>What a person may look at and throw away now.</summary>
    public static Forgery? ReviewOf(Game game, string id) =>
        game.Phase is Phase.Write or Phase.Dress && game.Answers.ContainsKey(id) ? game.Forgeries.GetValueOrDefault(id) : null;

    public static Game Approve(Game game, string id) => ReviewOf(game, id) is { } forgery ? Put(game, forgery with { IsApproved = true }) : game;

    /// <summary>Throws an imitation away. The next one takes its place, or somebody else's turn comes when there is none.</summary>
    public static Game Throw(Game game, string id, DateTimeOffset now)
    {
        if (ReviewOf(game, id) is not { IsApproved: false } forgery)
        {
            return game;
        }

        return forgery.Drafts.Count > 1
            ? Put(game, forgery with { Drafts = [.. forgery.Drafts.Skip(1)], SeenAt = now })
            : game with { Forgeries = game.Forgeries.Where(f => f.Key != id).ToDictionary() };
    }

    /// <summary>
    /// Whose imitations can be shown: a character's at once, and a person's when they have let it through or had their time to throw it away. One that
    /// its person has not had on their page is never shown.
    /// </summary>
    public static IReadOnlyList<string> Ready(Game game, IReadOnlyList<string> targets, DateTimeOffset now) => [.. targets.Where(id =>
        game.Answers.ContainsKey(id) && game.Forgeries.GetValueOrDefault(id) is { } forgery &&
        (game.Find(id) is { IsMadeUp: true } || forgery.IsApproved || forgery.SeenAt?.AddSeconds(ReviewSeconds) <= now))];

    /// <summary>
    /// Whether there is nothing left to wait for before the duels. Those whose turn it is are waited for, so that a spare who is ready sooner doesn't
    /// take a person's turn.
    /// </summary>
    /// <param name="pending">Whose imitations are still being made.</param>
    public static bool IsDressed(Game game, IReadOnlyList<string> targets, IReadOnlySet<string> here, IReadOnlySet<string> pending, DateTimeOffset now)
    {
        var hopeful = targets.Where(id => game.Answers.ContainsKey(id) && (game.Find(id) is { IsMadeUp: true } || here.Contains(id)) && (pending.Contains(id) || game.Forgeries.ContainsKey(id)));
        return !hopeful.Take(DuelsFor(game)).Except(Ready(game, targets, now)).Any();
    }

    /// <summary>Makes the duels of the round.</summary>
    /// <param name="ready">Whose imitations can be shown, see <see cref="Ready"/>.</param>
    public static Game Pair(Game game, IReadOnlyList<string> ready, Func<bool> coin) => game with
    {
        DuelIndex = 0,
        Duels =
        [
            .. ready
                .Select(id => (Id: id, Real: game.Answers[id], Forgery: game.Forgeries[id]))

                // An imitation that says the same as the person is no riddle, so another draft is taken
                .Select(d => (d.Id, d.Real, d.Forgery.Read, Fake: d.Forgery.Drafts.FirstOrDefault(f => f.IsDrawing || !IsSame(f.Text, d.Real.Text))))
                .Where(d => d.Fake != null)
                .Take(DuelsFor(game))
                .Select(d => new Duel(d.Id, game.Question!, d.Real, d.Fake!, coin(), d.Read)),
        ],
    };

    /// <summary>Whether two answers have mostly the same words.</summary>
    public static bool IsSame(string one, string other)
    {
        var (a, b) = (WordsOf(one).ToHashSet(), WordsOf(other).ToHashSet());
        return a.Count > 0 && b.Count > 0 && a.Intersect(b).Count() >= 0.7 * Math.Min(a.Count, b.Count) && Math.Abs(a.Count - b.Count) <= Math.Max(2, a.Count / 2);
    }

    public static Game ShowDuel(Game game, int index, DateTimeOffset ends) => game with { Phase = Phase.Duel, DuelIndex = index, Beat = Beat.Guess, Ends = ends };

    public static string? WhyNotGuess(Game game, string id, int side) =>
        game.Phase is not (Phase.Duel or Phase.Open) || game.Duel is not { } duel || game.Beat != Beat.Guess ? "Too late for this one." :
        side is not (0 or 1) ? "Choose one of the two." :
        game.Phase == Phase.Duel && game.Find(id) == null ? "Sit down to guess." :
        duel.Who == id ? "These are about you. Keep a straight face." : null;

    /// <summary>One guess each. Another press moves it.</summary>
    public static Game Guess(Game game, string id, int side) => WhyNotGuess(game, id, side) != null ? game : game with
    {
        Duels = [.. game.Duels.Select((d, i) => i == game.DuelIndex ? d with { Guesses = new Dictionary<string, int>(d.Guesses) { [id] = side } } : d)],
    };

    public static bool HasEveryoneGuessed(Game game, IReadOnlySet<string> here) =>
        game.Duel is { } duel && game.Players.All(p => p.Id == duel.Who || duel.Guesses.ContainsKey(p.Id) || (!p.IsMadeUp && !here.Contains(p.Id)));

    /// <summary>
    /// Shows which was which and gives the points: to everybody who was right, and to the Ringer and to the person by how many they fooled.
    /// </summary>
    public static Game Reveal(Game game)
    {
        if (game.Beat == Beat.Reveal || game.Duel is not { } duel)
        {
            return game;
        }

        game = game with { Beat = Beat.Reveal, Ends = null };

        if (game.Phase == Phase.Open || duel.Guesses.Count == 0)
        {
            return game;
        }

        var part = (double)duel.Fooled / duel.Guesses.Count;
        return Score(game, PartOf(PointsForRinger, part), p => p with
        {
            Fooled = p.Fooled + (p.Id == duel.Who ? duel.Fooled : 0),
            Judged = p.Judged + (p.Id == duel.Who ? duel.Guesses.Count : 0),
        }, p => p.Id == duel.Who ? PartOf(PointsForBluff, part) : duel.Guesses.TryGetValue(p.Id, out var side) && side == duel.RealSide ? PointsForGuess : 0);
    }

    /// <summary>Seats everybody who answered under a made-up name, with the Ringer among them.</summary>
    public static Game Seat(Game game, Answer ringers, Random random, DateTimeOffset ends)
    {
        var aliases = Look.Aliases.ToArray();
        random.Shuffle(aliases);
        var seats = game.Players.Where(p => game.Answers.ContainsKey(p.Id)).Select(p => (Who: p.Id, Answer: game.Answers[p.Id])).Append((Who: "", Answer: ringers)).ToArray();
        random.Shuffle(seats);
        return game with { Phase = Phase.Table, Beat = Beat.Guess, Ends = ends, Hunches = new Dictionary<string, int>(), Seats = [.. seats.Select((s, i) => new Seat(aliases[i], s.Who, s.Answer))] };
    }

    public static string? WhyNotHunch(Game game, string id, int seat) =>
        game.Phase != Phase.Table || game.Beat != Beat.Guess ? "Too late for this one." :
        game.Seats.ElementAtOrDefault(seat) is not { } chosen ? "Choose one of the answers." :
        game.Find(id) == null ? "Sit down to guess." :
        chosen.Who == id ? "That one is yours." : null;

    public static Game Hunch(Game game, string id, int seat) =>
        WhyNotHunch(game, id, seat) != null ? game : game with { Hunches = new Dictionary<string, int>(game.Hunches) { [id] = seat } };

    public static bool HasEveryoneHunched(Game game, IReadOnlySet<string> here) =>
        game.Players.All(p => game.Hunches.ContainsKey(p.Id) || (!p.IsMadeUp && !here.Contains(p.Id)));

    /// <summary>Gives the points of the last round. Being taken for the machine is worth something too.</summary>
    public static Game RevealTable(Game game)
    {
        if (game.Phase != Phase.Table || game.Beat == Beat.Reveal)
        {
            return game;
        }

        game = game with { Beat = Beat.Reveal, Ends = null };
        var ringer = game.Seats.ToList().FindIndex(s => s.Who.Length == 0);

        if (ringer < 0 || game.Hunches.Count == 0)
        {
            return game;
        }

        var fooled = (double)game.Hunches.Count(h => h.Value != ringer) / game.Hunches.Count;
        return Score(game, PartOf(PointsForRinger, fooled), p => p, p =>
            (game.Hunches.GetValueOrDefault(p.Id, -1) == ringer ? PointsForGuess : 0) + (PointsForMistaken * game.Hunches.Count(h => game.Seats[h.Value].Who == p.Id)));
    }

    public static string? WhyNotAsk(Game game, string text) =>
        game.Players.Any(p => p.IsMadeUp) ? "The characters only know the ready questions." :
        game.Waiting.Count >= MostWaiting ? "Enough questions are waiting already." :
        text.Count(char.IsLetter) < 5 ? "Write your question first." : null;

    /// <summary>Takes a question from the table for the next round in which people write.</summary>
    public static Game Ask(Game game, Question question)
    {
        if (WhyNotAsk(game, question.Text) != null)
        {
            return game;
        }

        var next = Enumerable.Range(game.Round + 1, Math.Max(0, game.Questions.Count - game.Round - 1))
            .FirstOrDefault(i => game.Questions[i] is { Kind: Kind.Write or Kind.Table, By.Length: 0 }, -1);
        return next < 0
            ? game with { Waiting = [.. game.Waiting, question] }
            : game with { Questions = [.. game.Questions.Select((q, i) => i == next ? question with { Kind = q.Kind } : q)] };
    }

    /// <summary>People share the first place when they have the same points.</summary>
    public static IReadOnlyList<Player> Winners(Game game) => [.. game.Players.Where(p => p.Score > 0 && p.Score == game.Players.Max(o => o.Score))];

    public static bool DoesRingerWin(Game game) => game.Players.All(p => p.Score < game.RingerScore);

    /// <summary>One line of plain text, cut to length without breaking a character in two. A phone's curly quotes would give a person away, so all are straight.</summary>
    public static string Clean(string text, int most)
    {
        text = new string([.. text.Select(c => c switch { '‘' or '’' or '´' => '\'', '“' or '”' or '„' => '"', _ => char.IsControl(c) ? ' ' : c })]);
        text = Gaps().Replace(text.Replace("…", "..."), " ").Trim();

        if (text.Length <= most)
        {
            return text;
        }

        // Only whole characters: an emoji can be many chars long
        var end = StringInfo.ParseCombiningCharacters(text).Last(start => start <= most);
        return text[..end].TrimEnd();
    }

    /// <summary>A drawing from a page, with everything out of place left out.</summary>
    public static IReadOnlyList<IReadOnlyList<int>> Clean(IReadOnlyList<IReadOnlyList<int>>? ink)
    {
        var left = MostPoints * 2;
        var clean = new List<IReadOnlyList<int>>();

        foreach (var stroke in (ink ?? []).Where(s => s.Count >= 2).Take(MostStrokes))
        {
            var length = Math.Min(left, stroke.Count) / 2 * 2;

            if (length == 0)
            {
                break;
            }

            clean.Add([.. stroke.Take(length).Select(v => Math.Clamp(v, 0, 1000))]);
            left -= length;
        }

        return clean;
    }

    public static IReadOnlyList<string> WordsOf(string text) => [.. Words().Matches(text.ToLowerInvariant()).Select(m => m.Value)];

    // An answer can be one emoji
    private static bool IsSaying(char c) => char.IsLetterOrDigit(c) || char.IsSurrogate(c);

    private static int PartOf(int points, double part) => (int)Math.Round(points * part / 10, MidpointRounding.AwayFromZero) * 10;

    private static Game Score(Game game, int ringer, Func<Player, Player> change, Func<Player, int> gain) => game with
    {
        RingerScore = game.RingerScore + ringer,
        RingerGained = game.RingerGained + ringer,
        Players = [.. game.Players.Select(p => change(p) with { Score = p.Score + gain(p), Gained = p.Gained + gain(p) })],
    };

    private static Game Open(Game game, int round) => game with
    {
        Phase = Phase.Write,
        Round = round,
        Beat = Beat.Guess,
        Answers = new Dictionary<string, Answer>(),
        Forgeries = new Dictionary<string, Forgery>(),
        Past = [.. game.Past, .. round == 0 ? [] : game.Duels],
        Duels = [],
        DuelIndex = 0,
        Seats = [],
        Hunches = new Dictionary<string, int>(),
        RingerGained = 0,
        Players = [.. game.Players.Select(p => p with { Gained = 0 })],
        Ends = null,
    };

    private static Game Put(Game game, Forgery forgery) => game with { Forgeries = new Dictionary<string, Forgery>(game.Forgeries) { [forgery.Who] = forgery } };

    private static Game Change(Game game, string id, Func<Player, Player> change) => game with { Players = [.. game.Players.Select(p => p.Id == id ? change(p) : p)] };

    private static string FreeName(IReadOnlyList<Player> players, string name)
    {
        name = Clean(name, LongestName);
        var free = name;

        for (var n = 2; players.Any(p => p.Name.Equals(free, StringComparison.OrdinalIgnoreCase)); n++)
        {
            free = $"{name} {n}";
        }

        return free;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Gaps();

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:'\p{L}+)?")]
    private static partial Regex Words();
}
