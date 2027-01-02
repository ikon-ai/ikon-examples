/// <summary>How much one person may have the planner do in a day. A day is a UTC day.</summary>
public static class Allowance
{
    /// <summary>Questions to the planner. Each runs a language model for up to 16 steps, which is the only thing in the app that costs money.</summary>
    public const int QuestionsPerDay = 20;

    /// <summary>The most characters of one question that reach the planner. The page's field has the same limit, but a page can be made to send more.</summary>
    public const int LongestQuestion = 300;

    /// <summary>What a person typed, as the planner gets it: without the space around it and no longer than <see cref="LongestQuestion"/>.</summary>
    public static string Cut(string words)
    {
        words = words.Trim();
        return words.Length > LongestQuestion ? words[..LongestQuestion] : words;
    }

    public const string Enough = "The planner has answered enough for today. The map still works, and the planner is back tomorrow.";
}
