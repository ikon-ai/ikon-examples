/// <summary>A sticking plaster on a fighter, from a hard fall. It is a keepsake, not a wound.</summary>
/// <param name="Spot">Where it sits, 0 to 5.</param>
public sealed record Plaster(int Spot);

/// <summary>What a fighter keeps from bout to bout.</summary>
/// <param name="Trust">How much they believe their coach, 0 to 1.</param>
/// <param name="Habits">How often a move has worked. The best of them are favourite moves.</param>
/// <param name="Lessons">For each threat, how well the fighter has learnt the right answer, 0 to 1.</param>
/// <param name="Notes">What the fighter remembers of the coach, the newest last.</param>
/// <param name="Agreed">What the two agreed on last.</param>
public sealed record Career(double Trust, int Wins, int Losses, IReadOnlyList<Plaster> Plasters, IReadOnlyDictionary<Move, int> Habits,
    IReadOnlyDictionary<Move, double> Lessons, IReadOnlyList<string> Notes, IReadOnlyList<Tactic> Agreed)
{
    public static Career New { get; } = new(0.55, 0, 0, [], new Dictionary<Move, int>(), new Dictionary<Move, double>(), [], []);

    public int Bouts => Wins + Losses;

    /// <summary>What everybody at the ring may know of it. What the fighter and the coach have talked about is between the two.</summary>
    public Career ForOthers() => this with { Notes = [], Agreed = [] };

    /// <summary>The moves that work best for this fighter, the best first.</summary>
    public IEnumerable<Move> Favourites => Habits.Where(h => h.Value >= 3).OrderByDescending(h => h.Value).ThenBy(h => h.Key).Select(h => h.Key).Take(2);
}

/// <summary>What happened in one bout that a career keeps. It is added to the career as it is stored, because the person may have another bout open on another page.</summary>
/// <param name="TrustGained">How much more the fighter believed the coach at the end than at the start. Less than 0 for less.</param>
/// <param name="Habits">Moves that worked in this bout.</param>
/// <param name="Answers">Threats that were answered rightly in this bout.</param>
/// <param name="Falls">Rounds lost by sitting down dizzy.</param>
/// <param name="Notes">What the fighter wants to remember of the talk.</param>
public sealed record Deeds(bool IsWon, double TrustGained, IReadOnlyDictionary<Move, int> Habits, IReadOnlyDictionary<Move, int> Answers, int Falls, IReadOnlyList<Tactic> Agreed, IReadOnlyList<string> Notes);

/// <summary>What a bout does to a career.</summary>
public static class Careers
{
    public const int MostNotes = 8;
    public const int MostPlasters = 4;

    // An answer that worked by command is half remembered after about three times
    private const double Learning = 0.14;
    private const double BestLesson = 0.8;

    public static Career After(Career career, Deeds deeds)
    {
        var after = career with
        {
            Trust = Math.Clamp(career.Trust + deeds.TrustGained + (deeds.IsWon ? 0.04 : -0.02), 0.2, 0.98),
            Wins = career.Wins + (deeds.IsWon ? 1 : 0),
            Losses = career.Losses + (deeds.IsWon ? 0 : 1),
            Plasters = deeds.Falls == 0 ? career.Plasters : [.. career.Plasters.Append(new Plaster((career.Losses * 2 + career.Wins + deeds.Falls) % 6)).TakeLast(MostPlasters)],
            Habits = Moves.Attacks.Append(Move.Circle).ToDictionary(m => m, m => Math.Min(99, career.Habits.GetValueOrDefault(m) + deeds.Habits.GetValueOrDefault(m))),
            Lessons = Moves.Threats.ToDictionary(t => t, t => Math.Min(BestLesson, 1 - (1 - career.Lessons.GetValueOrDefault(t)) * Math.Pow(1 - Learning, deeds.Answers.GetValueOrDefault(t)))),
            Agreed = deeds.Agreed.Count > 0 ? deeds.Agreed : career.Agreed,
        };
        return deeds.Notes.Aggregate(after, Remember);
    }

    public static Career Remember(Career career, string note) =>
        note.Trim() is { Length: > 0 } words ? career with { Notes = [.. career.Notes.Append(words.Length > 160 ? words[..160] : words).TakeLast(MostNotes)] } : career;
}
