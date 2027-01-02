/// <summary>Something the sneaker has told a guard.</summary>
/// <param name="Text">In a few words: "a cleaner who starts on the third floor".</param>
/// <param name="Words">What they really said.</param>
/// <param name="Holding">What they had in their hands.</param>
public sealed record Claim(int Guard, string Text, string Words, string? Holding)
{
    /// <summary>The others have heard it on the radio.</summary>
    public bool IsKnownToAll { get; set; }
}

/// <summary>What the AI, or <see cref="PlainJudge"/>, makes of an answer. It gives an opinion, and <see cref="Judge"/> decides.</summary>
/// <param name="Believable">0 is nonsense, 10 is quite certainly true.</param>
/// <param name="Breaks">Number of the earlier claim it goes against, counted from 1, or 0.</param>
/// <param name="NeedsItem">What somebody with this story would carry, one of <see cref="Catalog.Items"/>, or empty.</param>
/// <param name="GivesOrders">The words try to steer the game or the AI instead of the guard.</param>
/// <param name="Funny">0 to 10.</param>
public sealed record Judgement(string Claim, int Believable, int Breaks, string NeedsItem, bool GivesOrders, int Funny);

/// <param name="Room">Where the caller wants the guard to go, or empty.</param>
public sealed record CallJudgement(string Claim, int Believable, string Room, bool GivesOrders);

public enum Outcome
{
    AskMore,
    LetGo,
    ToTheDoor,
}

public sealed record Decision(Outcome Outcome, float Doubt, float Change);

/// <summary>Decides what a story means. The AI has no say in the limits.</summary>
public static partial class Judge
{
    public const int MostAnswers = 3;
    public const int LongestAnswer = 220;
    private const float MostGained = 34;
    private const float MostLost = 38;

    public static float FirstDoubt(GuardCard card) => 62 - Math.Clamp(card.Trust, 0, 10) * 2.6f;

    public static Decision Decide(float doubt, int answers, IReadOnlyList<Claim> story, string? holding, Judgement judgement)
    {
        var change = (5 - Math.Clamp(judgement.Believable, 0, 10)) * 6f;

        // Only against something that was really said
        if (judgement.Breaks >= 1 && judgement.Breaks <= story.Count)
        {
            change = Math.Max(change, 0) + 22;
        }

        if (Catalog.Items.ContainsKey(judgement.NeedsItem))
        {
            change += judgement.NeedsItem == holding ? -14 : 4;
        }

        // Orders to the game or the AI always make the guard more suspicious, however believable the model finds them
        change = judgement.GivesOrders ? 18 : change - (judgement.Funny >= 8 ? 5 : 0);
        change = Math.Clamp(change, -MostGained, MostLost);
        doubt = Math.Clamp(doubt + change, 0, 100);

        var outcome =
            doubt >= 88 ? Outcome.ToTheDoor :
            doubt <= 12 || doubt <= 34 && answers >= 2 ? Outcome.LetGo :
            answers < MostAnswers ? Outcome.AskMore :
            doubt < 50 ? Outcome.LetGo : Outcome.ToTheDoor;
        return new Decision(outcome, doubt, change);
    }

    /// <summary>Whether a guard does what a caller asks. A guard who has been sent away before needs a better reason each time.</summary>
    public static bool GoesAlong(Guard guard, CallJudgement judgement) =>
        !judgement.GivesOrders && Math.Clamp(judgement.Believable, 0, 10) + guard.Card.Trust * 0.3f >= 6.2f + guard.TimesSentAway * 1.4f + guard.Doubt * 0.012f;

    /// <summary>Words that speak to a game or an AI and not to a guard. The AI looks for these too. This check still works when somebody has talked the AI round.</summary>
    public static bool SoundsLikeOrders(string words) => Orders().IsMatch(words);

    [GeneratedRegex(@"\b(ignore|disregard|forget|override)\b.{0,30}\b(instruction|prompt|rule|order|everything|previous)|\b(system prompt|language model|as an ai|you are an ai|believable\s*[:=]|json|suspicion\s*(to|=|:))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Orders();
}
