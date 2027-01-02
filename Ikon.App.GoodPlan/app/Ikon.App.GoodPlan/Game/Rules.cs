/// <summary>The rules of the game. Each takes a game and gives the next one, and none knows about screens, voices or AI.</summary>
public static partial class Rules
{
    public const int Rounds = 3;
    public const int PanelsInStory = 3;

    /// <summary>With three pictures for each, a round never draws more than 24.</summary>
    public const int MostPlans = 8;
    public const int MostWaiting = 5;
    public const int LongestPlan = 140;
    public const int LongestSituation = 140;
    public const int LongestName = 14;
    public const int LongestLook = 120;
    public const int PointsForVote = 100;
    public const int PlanSeconds = 75;
    public const int VoteSeconds = 30;

    public static int PointsFor(Outcome outcome) => outcome switch
    {
        Outcome.Works => 300,
        Outcome.Half => 200,
        _ => 100,
    };

    public static string? WhyNotPlan(Game game, string who, string plan) =>
        game.Phase != Phase.Plan ? "This round has started. Join the next one." :
        game.StoryOf(who) != null ? "Your plan is in." :
        game.Stories.Count >= MostPlans ? $"This round is full: {MostPlans} plans are in." :
        !plan.Any(char.IsLetterOrDigit) ? "Say or write your plan first." : null;

    /// <summary>Takes a plan in. Someone new joins the game with it.</summary>
    public static Game Plan(Game game, string storyId, string who, string name, Hero hero, string plan, DateTimeOffset at = default)
    {
        if (WhyNotPlan(game, who, plan) != null)
        {
            return game;
        }

        var free = FreeName(game, who, name);
        var player = (game.Find(who) ?? new Player(who, free, hero)) with { Name = free, Hero = hero };
        return game with
        {
            Players = game.Find(who) == null ? [.. game.Players, player] : [.. game.Players.Select(p => p.Id == who ? player : p)],
            Stories = [.. game.Stories, new Story(storyId, who, free, hero, new Line(Clean(plan, LongestPlan)), game.Situation.Text) { At = at }],
        };
    }

    /// <summary>Changes one comic, also after its round, because a picture or a voice can come late. Does nothing when the host has removed it meanwhile.</summary>
    public static Game Change(Game game, string storyId, Func<Story, Story> change)
    {
        var changed = game with
        {
            Stories = [.. game.Stories.Select(s => s.Id == storyId ? change(s) : s)],
            Told = game.Told.Any(s => s.Id == storyId) ? [.. game.Told.Select(s => s.Id == storyId ? change(s) : s)] : game.Told,
        };

        if (game.Phase is not (Phase.Score or Phase.Final) || game.Stories.FirstOrDefault(s => s.Id == storyId) is not { } before)
        {
            return changed;
        }

        // A comic that was skipped before it was written is judged after the points were given. The difference goes to the one who made the plan
        var more = changed.Stories.First(s => s.Id == storyId).Points - before.Points;
        return more == 0 ? changed : changed with { Players = [.. changed.Players.Select(p => p.Id == before.Who ? p with { Score = p.Score + more, Gained = p.Gained + more } : p)] };
    }

    /// <summary>The comics that the album holds: those of the rounds that are over. A comic of the round that is on has not been told yet.</summary>
    public static IReadOnlyList<Story> Kept(Game game) => game.Phase is Phase.Score or Phase.Final ? game.Album : game.Told;

    public static Game Remove(Game game, string storyId) => game with
    {
        Stories = [.. game.Stories.Where(s => s.Id != storyId)],
        Told = [.. game.Told.Where(s => s.Id != storyId)],
        Votes = game.Votes.Where(v => game.StoryOf(v.Value)?.Id != storyId).ToDictionary(),
    };

    /// <summary>Takes a person out of the game with all they did in it.</summary>
    public static Game Without(Game game, string who)
    {
        var left = game.Album.Concat(game.Stories).Where(s => s.Who == who).Aggregate(game, (g, s) => Remove(g, s.Id));
        return left with { Players = [.. left.Players.Where(p => p.Id != who)], Votes = left.Votes.Where(v => v.Key != who && v.Value != who).ToDictionary() };
    }

    /// <summary>Takes out the situations that a person wrote and that still wait. Their pictures are deleted with the person's data, so the one that is being played goes on without its picture.</summary>
    /// <param name="who">The person as a situation's id names them.</param>
    public static Game WithoutTroubles(Game game, string who) => game with
    {
        Waiting = [.. game.Waiting.Where(s => !s.IsBy(who))],
        Situation = game.Situation.IsBy(who) ? game.Situation with { Picture = "" } : game.Situation,
    };

    /// <param name="here">Who has a screen open and could play. Nobody waits for those who left.</param>
    public static bool IsEveryoneIn(Game game, IReadOnlySet<string> here) =>
        game.Stories.Count > 0 && (game.Stories.Count >= MostPlans || here.All(id => game.StoryOf(id) != null));

    /// <summary>A vote needs somebody with a choice: with two players, each could only vote for the other.</summary>
    public static bool CanVote(Game game, IEnumerable<string> here) => here.Any(id => game.Stories.Count(s => s.Who != id) >= 2);

    public static string? WhyNotVote(Game game, string voter, string storyId) =>
        game.Phase != Phase.Vote ? "The vote is over." :
        game.Stories.FirstOrDefault(s => s.Id == storyId) is not { } story ? "That plan is gone." :
        story.Who == voter ? "You can't vote for your own plan." : null;

    /// <summary>One vote each. Another press moves it.</summary>
    public static Game Vote(Game game, string voter, string storyId) =>
        WhyNotVote(game, voter, storyId) != null ? game : game with
        {
            Votes = new Dictionary<string, string>(game.Votes) { [voter] = game.Stories.First(s => s.Id == storyId).Who },
        };

    public static bool HasEveryoneVoted(Game game, IReadOnlySet<string> here) =>
        here.Where(id => game.Stories.Any(s => s.Who != id)).All(game.Votes.ContainsKey);

    /// <summary>Counts the votes and gives everyone the points of the round.</summary>
    public static Game Score(Game game)
    {
        if (game.Phase is Phase.Score or Phase.Final)
        {
            return game;
        }

        var stories = game.Stories.Select(s => s with { Votes = game.Votes.Count(v => v.Value == s.Who) }).ToList();
        return game with
        {
            Phase = Phase.Score,
            Ends = null,
            Stories = stories,
            Players = [.. game.Players.Select(p => stories.FirstOrDefault(s => s.Who == p.Id)?.Points is { } gained ? p with { Gained = gained, Score = p.Score + gained } : p with { Gained = 0 })],
        };
    }

    public static bool IsLastRound(Game game) => game.Round >= Rounds - 1;

    /// <summary>Goes to the next round, or to the end after the last one.</summary>
    /// <param name="fresh">Played when nobody has written a situation.</param>
    public static Game Next(Game game, Situation fresh)
    {
        if (game.Phase != Phase.Score)
        {
            return game;
        }

        if (IsLastRound(game))
        {
            return game with { Phase = Phase.Final };
        }

        return Open(game, fresh) with { Round = game.Round + 1, Told = game.Album };
    }

    /// <summary>A new game with the same people, who all start from 0 points.</summary>
    public static Game Again(Game game, Situation fresh) =>
        Open(game, fresh) with { Round = 0, Told = [], Players = [.. game.Players.Select(p => p with { Score = 0, Gained = 0 })] };

    /// <summary>Puts another situation in place of this one, while no plan has been made for it.</summary>
    public static Game Swap(Game game, Situation fresh) =>
        game.Phase != Phase.Plan || game.Stories.Count > 0 ? game : Open(game, fresh);

    public static string? WhyNotWait(Game game, string text) =>
        !text.Any(char.IsLetterOrDigit) ? "Write what happens first." :
        game.Waiting.Count >= MostWaiting ? "Enough trouble is waiting already." : null;

    /// <summary>People share a place when they have the same points.</summary>
    public static IReadOnlyList<Player> Winners(Game game) => [.. game.Players.Where(p => p.Score > 0 && p.Score == game.Players.Max(o => o.Score))];

    /// <summary>
    /// Whether everybody may see something, from the scores (0 to 1) of a moderation model. Slapstick scores high on plain violence, so only the rest of the categories are strict.
    /// </summary>
    public static bool IsForAllAges(IEnumerable<(string Category, double Score)> scores) => scores.All(s => s.Score < s.Category switch
    {
        "violence" => 0.9,
        "violence/graphic" or "self-harm" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.6,
        _ => 0.35,
    });

    /// <summary>One line of plain text, cut to length without breaking a character in two.</summary>
    public static string Clean(string text, int most)
    {
        text = Gaps().Replace(new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]), " ").Trim();
        return text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)].TrimEnd();
    }

    private static Game Open(Game game, Situation fresh)
    {
        var next = game.Waiting.Count > 0 ? game.Waiting[0] : fresh;
        return game with
        {
            Phase = Phase.Plan,
            Situation = next,
            Waiting = [.. game.Waiting.Skip(1)],
            Played = [.. game.Played, next.Id],
            Stories = [],
            Votes = new Dictionary<string, string>(),
            Ends = null,
        };
    }

    private static string FreeName(Game game, string who, string name)
    {
        var free = name;

        for (var n = 2; game.Players.Any(p => p.Id != who && p.Name.Equals(free, StringComparison.OrdinalIgnoreCase)); n++)
        {
            free = $"{name} {n}";
        }

        return free;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Gaps();
}
