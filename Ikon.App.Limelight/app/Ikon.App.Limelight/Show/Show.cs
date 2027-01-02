public enum Kind
{
    /// <summary>Four answers, one of them right. The quicker, the better.</summary>
    Choice,

    /// <summary>Everyone guesses a number, and the closer, the better.</summary>
    Number,

    /// <summary>Everyone writes a false answer, and then looks for the true one among them.</summary>
    Bluff,

    /// <summary>Everyone answers in their own words, and the host judges.</summary>
    Words,
}

public enum Phase
{
    Lobby,
    Intro,
    Ask,

    /// <summary>Looking for the truth among the bluffs.</summary>
    Pick,
    Judge,
    Reveal,
    Final,
}

/// <param name="Options">The four answers of a <see cref="Kind.Choice"/>, or false answers that fill up a <see cref="Kind.Bluff"/>.</param>
/// <param name="Truth">The right answer in words. Empty when there is none.</param>
/// <param name="Worthless">How far off a guess gets no points.</param>
/// <param name="Fact">Something worth knowing about the answer.</param>
public sealed record Question(Kind Kind, string Ask, IReadOnlyList<string> Options, string Truth, double Number = 0, double Worthless = 1, string Unit = "", string Fact = "")
{
    public int Seconds => Kind switch
    {
        Kind.Choice => 20,
        Kind.Number => 25,
        _ => 50,
    };
}

/// <param name="Color">Which of the colours is theirs, from 0.</param>
/// <param name="Gained">The points from the last question.</param>
public sealed record Contestant(string Id, string Name, int Color, int Score = 0, int Gained = 0);

/// <summary>Whether something that a person wrote may be shown to the others.</summary>
public enum Fit
{
    /// <summary>Nobody has checked it, or the check could not run. It is not shown.</summary>
    Unknown,
    Yes,
    No,
}

/// <param name="Left">How much of the time was left, from 1 to 0.</param>
/// <param name="Fit">Only the words of a <see cref="Kind.Bluff"/> or <see cref="Kind.Words"/> answer are checked. A choice is one of the show's own, and of a guess only the number is shown.</param>
public sealed record Answer(string Text, double Number, double Left, Fit Fit = Fit.Unknown);

/// <param name="Text">Empty when its only writer has left and taken it along.</param>
/// <param name="By">Who wrote it. Empty for the truth and for the show's own false answers.</param>
public sealed record Claim(string Text, IReadOnlyList<string> By, bool IsTrue);

public sealed record Verdict(string Who, int Points, string Comment);

/// <summary>Everything about one show. The rules that change it are in <see cref="Rules"/>.</summary>
public sealed record Show
{
    public string Topic { get; init; } = "";
    public Phase Phase { get; init; }
    public IReadOnlyList<Question> Questions { get; init; } = [];

    /// <summary>The question that is on, from 0.</summary>
    public int At { get; init; }
    public IReadOnlyList<Contestant> Cast { get; init; } = [];
    public IReadOnlyDictionary<string, Answer> Answers { get; init; } = new Dictionary<string, Answer>();

    /// <summary>What is on the board to choose from in a bluff.</summary>
    public IReadOnlyList<Claim> Claims { get; init; } = [];

    /// <summary>Which claim each contestant took for the truth.</summary>
    public IReadOnlyDictionary<string, int> Picks { get; init; } = new Dictionary<string, int>();
    public IReadOnlyList<Verdict> Verdicts { get; init; } = [];
    public DateTimeOffset Ends { get; init; }
    public int Seconds { get; init; }

    public Question? Question => At < Questions.Count && Phase is Phase.Ask or Phase.Pick or Phase.Judge or Phase.Reveal ? Questions[At] : null;

    public Contestant? Find(string id) => Cast.FirstOrDefault(c => c.Id == id);

    public IReadOnlyList<Contestant> Standings => [.. Cast.OrderByDescending(c => c.Score)];

    /// <summary>1 for the best. Equal scores share a place.</summary>
    public int PlaceOf(Contestant who) => 1 + Cast.Count(c => c.Score > who.Score);
}
