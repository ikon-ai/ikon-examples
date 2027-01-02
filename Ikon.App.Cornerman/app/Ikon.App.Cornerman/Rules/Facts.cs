/// <summary>What is true about a bout, in sentences for the AI. A fighter speaks of nothing else.</summary>
public static class Facts
{
    public static string Of(Bout bout, int who, Career career, string rival)
    {
        var (me, you) = (bout.Fighters[who], bout.Fighters[1 - who]);
        var (mine, theirs) = (bout.Tallies[who], bout.Tallies[1 - who]);
        var facts = new List<string>
        {
            $"You wrestle against {rival}. It is round {bout.Round} of at most 3. You have won {bout.Rounds[who]} and {rival} has won {bout.Rounds[1 - who]}.",
            $"Your balance is {me.Balance:0} of 100 and your breath {me.Breath:0} of 100. The balance of {rival} is {you.Balance:0} and their breath {you.Breath:0}.",
            $"You {(me.Trust > 0.7 ? "trust your coach a lot" : me.Trust > 0.45 ? "trust your coach" : "do not trust your coach much yet")}.",
        };

        if (theirs.Habits.Count > 0)
        {
            facts.Add($"{rival} has hit you in this bout: {Count(theirs.Habits)}.");
        }

        if (mine.Habits.Count > 0)
        {
            facts.Add($"What has worked for you in this bout: {Count(mine.Habits)}.");
        }

        if (mine.Answers.Count > 0)
        {
            facts.Add($"Thanks to your coach's shouts you escaped: {Count(mine.Answers)}.");
        }

        if (mine.BadAdvice > 0)
        {
            facts.Add($"{mine.BadAdvice} times you were hit while doing what your coach said.");
        }

        if (career.Bouts > 0)
        {
            facts.Add($"With this coach you have won {career.Wins} bouts and lost {career.Losses}.");
        }

        if (career.Favourites.Any())
        {
            facts.Add($"Your favourite moves are {string.Join(" and ", career.Favourites.Select(Name))}.");
        }

        if (career.Agreed.Count > 0)
        {
            facts.Add($"Last time you agreed on: {string.Join(", ", career.Agreed.Select(Tactics.Words))}.");
        }

        if (career.Notes.Count > 0)
        {
            facts.Add($"You remember about your coach: {string.Join(" ", career.Notes)}");
        }

        return string.Join("\n", facts);
    }

    public static string Name(Move move) => move switch
    {
        Move.Belly => "belly bump",
        Move.Grab => "throw",
        Move.Tickle => "tickle",
        Move.Pie => "pie",
        Move.Roll => "roll",
        _ => "sneaking behind",
    };

    private static string Count(IReadOnlyDictionary<Move, int> moves) => string.Join(", ", moves.OrderByDescending(m => m.Value).Select(m => $"{Name(m.Key)} {m.Value} times"));
}
