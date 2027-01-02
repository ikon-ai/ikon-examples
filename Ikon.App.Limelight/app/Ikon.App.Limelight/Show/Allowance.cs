/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A show that is written, hosted and spoken. Whoever starts it pays for all in the room.</summary>
    Show,

    /// <summary>A name that has to be checked before it goes on the wall.</summary>
    Name,

    /// <summary>An answer in a person's own words, which is checked and judged.</summary>
    Answer,
}

/// <summary>How much each person can use in a day. A long evening with friends stays below these limits.</summary>
public static class Allowance
{
    public static int Most(Costly what) => what switch
    {
        Costly.Show => 12,
        Costly.Name => 20,
        _ => 60,
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Show => "That was the last show for today. Watt is back tomorrow.",
        Costly.Name => "You have changed your name often enough today.",
        _ => "You have used up today's written answers. You can still play the questions with choices and numbers.",
    };
}
