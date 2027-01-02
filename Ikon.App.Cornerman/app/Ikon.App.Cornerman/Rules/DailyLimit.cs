/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A minute in which the recognizer listens.</summary>
    Minute,

    /// <summary>Something that the fighter's AI thinks up.</summary>
    Thought,

    /// <summary>A new name, which is checked first and then said by the announcer.</summary>
    Name,

    /// <summary>A line that is spoken for this person only and not kept: an AI wrote it, or it has a name in it that somebody chose.</summary>
    Line,
}

/// <summary>How much of it one person gets in a day. A long evening stays below, and the buttons and the ready lines have no limit.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Minute => 60,
        Costly.Thought => 120,
        Costly.Line => 300,
        _ => 20,
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Minute => "You have shouted enough for today. The buttons still work.",
        Costly.Name => "That's enough new names for today.",
        Costly.Line => "The voices have talked enough for today. You can still read them.",
        _ => "Your fighter has talked enough for today.",
    };
}
