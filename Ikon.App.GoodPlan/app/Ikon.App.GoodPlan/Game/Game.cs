/// <summary>Where a round is.</summary>
public enum Phase
{
    /// <summary>Everyone says how they would deal with the situation.</summary>
    Plan,

    /// <summary>The comics are told one after another.</summary>
    Tell,

    /// <summary>Everyone votes for the best plan.</summary>
    Vote,
    Score,
    Final,
}

/// <summary>What came of a plan.</summary>
public enum Outcome
{
    Works,
    Half,
    Backfires,
}

/// <summary>The sound effects. Each name is a sound in frontend-node/src/lib/comic/sounds.ts.</summary>
public enum Sound
{
    Boing,
    Splash,
    Crash,
    Pop,
    Whoosh,
    SlideUp,
    SlideDown,
    Trombone,
    Tada,
    Splat,
    Squeak,
    Rumble,
    Ding,
    Honk,
    Tiptoe,
    Drumroll,
}

/// <param name="Picture">The address of its picture. Empty while it is drawn, or when it couldn't be.</param>
/// <param name="By">Who wrote it. Empty for one that came with the app.</param>
public sealed record Situation(string Id, string Text, string Picture = "", string By = "")
{
    /// <summary>The id of a situation that a person wrote. Its picture is kept under the person, hashed, and not in an album: it waits from one game to the next, and an album can be deleted meanwhile.</summary>
    public static string IdOf(string who, string name) => $"{who}/{name}";

    /// <summary>Whether this person, hashed, wrote it.</summary>
    public bool IsBy(string who) => By.Length > 0 && Id.StartsWith($"{who}/", StringComparison.Ordinal);

    /// <summary>Where the picture is in the app's public files.</summary>
    public string Path => By.Length == 0 ? $"situations/{Id}.jpg" : $"{Gallery.Troubles}/{Id}.jpg";
}

/// <param name="Look">What the character looks like, for the illustrator.</param>
/// <param name="Path">Where its portrait is in the app's public files.</param>
/// <param name="Url">The address of the portrait.</param>
public sealed record Hero(string Look, string Path, string Url);

public sealed record Player(string Id, string Name, Hero Hero, int Score = 0, int Gained = 0);

/// <param name="Voice">The address of the narrator's words. Empty until they are spoken.</param>
public sealed record Line(string Text, string Voice = "", double Seconds = 0);

/// <param name="Noise">The sound as it is lettered in the picture, such as "BOING". May be empty.</param>
/// <param name="IsDrawn">The illustrator is done, although the picture is empty when it failed.</param>
public sealed record Panel(Line Caption, string Noise, Sound Sound, string Picture = "", bool IsDrawn = false);

/// <summary>One plan and the comic that tells what came of it.</summary>
/// <param name="Quote">The words of the plan that decided the outcome.</param>
/// <param name="Reason">Why it went as it did, about those words.</param>
/// <param name="Panels">Empty until the story is written.</param>
public sealed record Story(string Id, string Who, string Name, Hero Hero, Line Plan, string Situation)
{
    /// <summary>When the plan was sent.</summary>
    public DateTimeOffset At { get; init; }
    public Outcome Outcome { get; init; }
    public string Title { get; init; } = "";
    public string Quote { get; init; } = "";
    public Line Reason { get; init; } = new("");
    public IReadOnlyList<Panel> Panels { get; init; } = [];
    public int Votes { get; init; }

    public bool IsWritten => Panels.Count > 0;

    /// <summary>A plan that nobody has judged, because its comic was skipped before it was written, counts like a lost comic: half a success.</summary>
    public int Points => Rules.PointsFor(IsWritten ? Outcome : Outcome.Half) + (Votes * Rules.PointsForVote);
}

/// <summary>Everything about one game. The rules that change it are in <see cref="Rules"/>.</summary>
public sealed record Game(Situation Situation)
{
    public Phase Phase { get; init; }

    /// <summary>From 0.</summary>
    public int Round { get; init; }
    public IReadOnlyList<Player> Players { get; init; } = [];

    /// <summary>The comics of this round, in the order the plans came.</summary>
    public IReadOnlyList<Story> Stories { get; init; } = [];

    /// <summary>The comics of the rounds before this one.</summary>
    public IReadOnlyList<Story> Told { get; init; } = [];

    /// <summary>Whose story each voter chose.</summary>
    public IReadOnlyDictionary<string, string> Votes { get; init; } = new Dictionary<string, string>();

    /// <summary>Situations that people have written, the next one first.</summary>
    public IReadOnlyList<Situation> Waiting { get; init; } = [];

    /// <summary>The situations played so far, so that none comes twice.</summary>
    public IReadOnlyList<string> Played { get; init; } = [Situation.Id];

    /// <summary>When the time for plans or votes is up, or null when nobody waits.</summary>
    public DateTimeOffset? Ends { get; init; }

    public Player? Find(string id) => Players.FirstOrDefault(p => p.Id == id);

    public Story? StoryOf(string id) => Stories.FirstOrDefault(s => s.Who == id);

    public IReadOnlyList<Player> Standings => [.. Players.OrderByDescending(p => p.Score)];

    public IReadOnlyList<Story> Album => [.. Told, .. Stories.Where(s => s.IsWritten)];
}
