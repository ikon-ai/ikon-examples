/// <summary>Where a game is.</summary>
public enum Phase
{
    /// <summary>A ready duel about a made-up character, for somebody who has just opened the page.</summary>
    Open,

    /// <summary>People sit down, draw their faces and say hello.</summary>
    Lobby,

    /// <summary>Everybody answers the question, and the Ringer writes as somebody.</summary>
    Write,

    /// <summary>Everybody has answered, and the Ringer gets ready.</summary>
    Dress,

    /// <summary>Two answers under one name.</summary>
    Duel,

    /// <summary>All answers under made-up names, and one of them is the Ringer's.</summary>
    Table,
    Score,
    Final,
}

public enum Kind
{
    Write,
    Draw,
    Say,

    /// <summary>The last round, in which the Ringer sits among the others.</summary>
    Table,
}

/// <summary>How far a duel or the last table has been shown.</summary>
public enum Beat
{
    Guess,

    /// <summary>Nobody can change their guess any more, and nothing is told yet.</summary>
    Hush,
    Reveal,
}

/// <param name="By">The name of the person who wrote it. Empty for a ready one.</param>
public sealed record Question(string Id, Kind Kind, string Text, string By = "");

/// <summary>What somebody wrote, said or drew.</summary>
/// <param name="Ink">The strokes of a drawing: x and y in turn, from 0 to 1000.</param>
public sealed record Answer(string Text, IReadOnlyList<IReadOnlyList<int>> Ink)
{
    public static Answer Of(string text) => new(text, []);

    public static Answer Of(IReadOnlyList<IReadOnlyList<int>> ink) => new("", ink);

    public bool IsDrawing => Ink.Count > 0;
}

/// <summary>Something a person has written in this room. It is all the Ringer knows about them.</summary>
public sealed record Sample(Kind Kind, string Question, Answer Answer)
{
    /// <summary>The name of the person who wrote the question. Empty for a ready one.</summary>
    public string By { get; init; } = "";
}

/// <param name="Color">The number of their colour in <see cref="Look.Inks"/>.</param>
/// <param name="Face">Their own drawing of themselves. Empty when they chose their first letter instead.</param>
/// <param name="Samples">In the order in which they were written.</param>
/// <param name="Fooled">How many guesses about this person's answers were wrong.</param>
/// <param name="Judged">How many guesses there were about them.</param>
public sealed record Player(string Id, string Name, int Color, IReadOnlyList<IReadOnlyList<int>> Face, bool IsMadeUp = false)
{
    public DateTimeOffset SatAt { get; init; }
    public IReadOnlyList<Sample> Samples { get; init; } = [];
    public int Score { get; init; }
    public int Gained { get; init; }
    public int Fooled { get; init; }
    public int Judged { get; init; }
}

/// <summary>An imitation that the Ringer has ready, and the ones it can use instead.</summary>
/// <param name="Read">How much by that person it had read when it wrote.</param>
/// <param name="IsApproved">The person has seen it and lets it be shown.</param>
public sealed record Forgery(string Who, IReadOnlyList<Answer> Drafts, int Read, bool IsApproved = false, DateTimeOffset? SeenAt = null);

/// <param name="IsRealFirst">Whether the person's own answer is the first of the two.</param>
/// <param name="Guesses">Who took which side for the real one: 0 or 1.</param>
public sealed record Duel(string Who, Question Question, Answer Real, Answer Fake, bool IsRealFirst, int Read)
{
    public IReadOnlyDictionary<string, int> Guesses { get; init; } = new Dictionary<string, int>();

    public int RealSide => IsRealFirst ? 0 : 1;
    public int Fooled => Guesses.Count(g => g.Value != RealSide);

    public Answer Side(int side) => side == RealSide ? Real : Fake;
}

/// <summary>A place at the last table.</summary>
/// <param name="Alias">The made-up name the answer is shown under.</param>
/// <param name="Who">Empty for the Ringer.</param>
public sealed record Seat(string Alias, string Who, Answer Answer);

/// <summary>The whole game. It holds the answers to its own riddles, so it never leaves the server as it is.</summary>
public sealed record Game
{
    public Phase Phase { get; init; } = Phase.Open;
    public Beat Beat { get; init; }
    public IReadOnlyList<Player> Players { get; init; } = [];
    public IReadOnlyList<Question> Questions { get; init; } = [];
    public int Round { get; init; }
    public IReadOnlyDictionary<string, Answer> Answers { get; init; } = new Dictionary<string, Answer>();
    public IReadOnlyDictionary<string, Forgery> Forgeries { get; init; } = new Dictionary<string, Forgery>();

    /// <summary>The duels of this round, and of the first page.</summary>
    public IReadOnlyList<Duel> Duels { get; init; } = [];
    public int DuelIndex { get; init; }

    /// <summary>The duels of the rounds before.</summary>
    public IReadOnlyList<Duel> Past { get; init; } = [];
    public IReadOnlyList<Seat> Seats { get; init; } = [];

    /// <summary>Which seat each person takes for the Ringer's.</summary>
    public IReadOnlyDictionary<string, int> Hunches { get; init; } = new Dictionary<string, int>();

    /// <summary>Questions that people at the table have written for later rounds.</summary>
    public IReadOnlyList<Question> Waiting { get; init; } = [];
    public IReadOnlyList<string> Asked { get; init; } = [];
    public int RingerScore { get; init; }
    public int RingerGained { get; init; }

    /// <summary>When the time is up, or null when nobody waits.</summary>
    public DateTimeOffset? Ends { get; init; }

    public Question? Question => Questions.ElementAtOrDefault(Round);
    public Duel? Duel => Duels.ElementAtOrDefault(DuelIndex);
    public bool IsLastRound => Round >= Questions.Count - 1;
    public IReadOnlyList<Player> People => [.. Players.Where(p => !p.IsMadeUp)];
    public IReadOnlyList<Player> Standings => [.. Players.OrderByDescending(p => p.Score)];
    public IEnumerable<Duel> AllDuels => Past.Concat(Phase is Phase.Open ? [] : Duels);

    public Player? Find(string id) => Players.FirstOrDefault(p => p.Id == id);
}
