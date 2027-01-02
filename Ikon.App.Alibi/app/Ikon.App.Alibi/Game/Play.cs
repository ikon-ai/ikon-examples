public enum Phase { Asking, Voting, Solved, GivenUp }

/// <summary>One case as a room plays it. It knows the truth, so it stays on the server.</summary>
/// <param name="Board">The cards that have been turned up: what was said, and the things somebody has picked up.</param>
/// <param name="Caught">Whose lie has been caught, in that order.</param>
/// <param name="Cleared">Who was named and didn't do it.</param>
/// <param name="Began">When the first question was asked.</param>
/// <param name="Votes">Who each detective names.</param>
/// <param name="Forgotten">Who has deleted their data during this case. It isn't kept for them when it ends.</param>
public sealed record Play(Case Case, Phase Phase = Phase.Asking, IReadOnlyList<Card>? Board = null, IReadOnlyList<int>? Caught = null, IReadOnlyList<int>? Cleared = null, int Questions = 0,
    DateTimeOffset? Began = null, DateTimeOffset? Ended = null, IReadOnlyDictionary<string, int>? Votes = null, DateTimeOffset? VoteEnds = null, IReadOnlyList<string>? Forgotten = null)
{
    public IReadOnlyList<string> Forgotten { get; init; } = Forgotten ?? [];
    public IReadOnlyList<Card> Board { get; init; } = Board ?? [];
    public IReadOnlyList<int> Caught { get; init; } = Caught ?? [];
    public IReadOnlyList<int> Cleared { get; init; } = Cleared ?? [];
    public IReadOnlyDictionary<string, int> Votes { get; init; } = Votes ?? new Dictionary<string, int>();
    public IReadOnlySet<int> CaughtSet => Caught.ToHashSet();
    public bool IsOver => Phase is Phase.Solved or Phase.GivenUp;
}

/// <summary>What came of laying two cards against each other.</summary>
/// <param name="Liar">Who is caught, or null when both cards can be true.</param>
public sealed record Clash(Card A, Card B, int? Liar);

/// <summary>The rules. Each takes a play and gives the next one, and none knows about pages, voices or AI.</summary>
public static partial class Rules
{
    public const int LongestQuestion = 200;
    public const int VoteSeconds = 30;

    /// <summary>A pair that doesn't fit costs as much as asking and a hint twice that, so that trying every pair isn't the quick way.</summary>
    public const int PriceOfMiss = 1;
    public const int PriceOfHint = 2;
    public const int PriceOfWrongName = 3;

    public static string? WhyNotAsk(Play play, string words) =>
        play.IsOver ? "This case is closed." :
        !words.Any(char.IsLetterOrDigit) ? "Say or write a question first." : null;

    /// <summary>Counts a question that was answered. An answer that comes when the case is closed changes nothing.</summary>
    public static Play Ask(Play play, DateTimeOffset now) => play.IsOver ? play : play with { Questions = play.Questions + 1, Began = play.Began ?? now };

    /// <summary>Puts what somebody said, or a thing somebody picked up, on the board.</summary>
    public static Play TurnUp(Play play, IEnumerable<Card> cards) => play with { Board = [.. play.Board.Union(cards)] };

    public static string? WhyNotLay(Play play, Card a, Card b) =>
        play.IsOver ? "This case is closed." :
        !play.Board.Contains(a) || !play.Board.Contains(b) ? "Those cards aren't on the board." :
        a == b ? "Lay two different cards." : null;

    public static (Play Play, Clash Clash) Lay(Play play, Card a, Card b)
    {
        var liar = Logic.Liar(play.Case.Plot, play.CaughtSet, a, b);
        return liar is { } caught
            ? (play with { Caught = [.. play.Caught, caught] }, new Clash(a, b, caught))
            : (play with { Questions = play.Questions + PriceOfMiss }, new Clash(a, b, null));
    }

    public static string? WhyNotName(Play play) =>
        play.IsOver ? "This case is closed." :
        play.Caught.Count == 0 ? "Catch a lie first." : null;

    /// <summary>One vote each. Another press moves it.</summary>
    public static Play Vote(Play play, string who, int suspect, DateTimeOffset now) =>
        WhyNotName(play) != null || play.Cleared.Contains(suspect) || suspect < 0 || suspect >= play.Case.Suspects.Count ? play : play with
        {
            Phase = Phase.Voting,
            VoteEnds = play.VoteEnds ?? now.AddSeconds(VoteSeconds),
            Votes = new Dictionary<string, int>(play.Votes) { [who] = suspect },
        };

    /// <summary>Whether the vote that ends then is still open. A wrong name closes a vote, and the clock of that one must not count the next.</summary>
    public static bool IsVote(Play play, DateTimeOffset? ends) => play.Phase == Phase.Voting && play.VoteEnds == ends;

    /// <param name="here">Who has a page open and can vote. Nobody waits for those who left.</param>
    public static bool HasEveryoneVoted(Play play, IReadOnlySet<string> here) => play.Votes.Count > 0 && here.All(play.Votes.ContainsKey);

    /// <summary>Counts the votes. The one with the most is named, and on a draw the first of them that somebody chose.</summary>
    public static Play Count(Play play, DateTimeOffset now)
    {
        if (play.Phase != Phase.Voting || play.Votes.Count == 0)
        {
            return play;
        }

        var named = play.Votes.Values.GroupBy(v => v).MaxBy(g => g.Count())!.Key;
        var open = play with { Votes = new Dictionary<string, int>(), VoteEnds = null };
        return named == play.Case.Plot.Culprit
            ? open with { Phase = Phase.Solved, Ended = now }
            : open with { Phase = Phase.Asking, Cleared = [.. play.Cleared, named], Questions = play.Questions + PriceOfWrongName };
    }

    /// <summary>Somebody deletes their data while the case is on.</summary>
    public static Play Forget(Play play, string who) => play.Forgotten.Contains(who) ? play : play with { Forgotten = [.. play.Forgotten, who] };

    /// <summary>For whom of those present the case is kept as played.</summary>
    public static IReadOnlyList<string> WhoRemembers(Play play, IEnumerable<string> here) => [.. here.Except(play.Forgotten)];

    public static Play GiveUp(Play play, DateTimeOffset now) => play.IsOver ? play : play with { Phase = Phase.GivenUp, Ended = now, VoteEnds = null };

    /// <summary>The smallest push that helps: a time at which two cards on the board don't fit, or else a card that is worth turning up.</summary>
    public static Hint HintFor(Play play)
    {
        var (plot, caught) = (play.Case.Plot, play.CaughtSet);

        if (caught.Contains(plot.Culprit))
        {
            return new Hint(HintKind.Name, 0);
        }

        if (Logic.FindLie(plot, caught, play.Board) is { } ready)
        {
            return new Hint(HintKind.Lay, Logic.TimeOf(plot, ready.A));
        }

        var missing = Logic.AllCards(plot).Except(play.Board).ToList();

        // One card more is enough
        foreach (var card in missing)
        {
            if (Logic.FindLie(plot, caught, [.. play.Board, card]) != null)
            {
                return HintAt(card);
            }
        }

        // Two are needed, so the first of them
        return Logic.FindLie(plot, caught, [.. play.Board, .. missing]) is { } far ? HintAt(play.Board.Contains(far.B) ? far.A : far.B) : new Hint(HintKind.Name, 0);
    }

    private static Hint HintAt(Card card) => card.Suspect is { } suspect ? new Hint(HintKind.Ask, card.Index, suspect) : new Hint(HintKind.Look, card.Index);

    /// <summary>
    /// Whether everybody may see something, from the scores (0 to 1) of a moderation model. Calling a suspect a lying old fox scores high on harassment, and comic trouble on plain violence, so those two have room.
    /// </summary>
    public static bool IsForAllAges(IEnumerable<(string Category, double Score)> scores) => scores.All(s => s.Score < s.Category switch
    {
        "harassment" => 0.92,
        "violence" => 0.8,
        "violence/graphic" or "harassment/threatening" or "self-harm" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.5,
        _ => 0.35,
    });

    /// <summary>One line of plain text, cut to length without breaking a character in two.</summary>
    public static string Clean(string text, int most)
    {
        text = Gaps().Replace(new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]), " ").Trim();
        return text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)].TrimEnd();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Gaps();
}

public enum HintKind { Ask, Look, Lay, Name }

/// <param name="Index">A time for Ask and Lay, a thing for Look.</param>
public sealed record Hint(HintKind Kind, int Index, int Suspect = 0);
