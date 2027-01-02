/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>One press of the button to talk, which a recognizer turns into words.</summary>
    Talk,

    /// <summary>A line or an answer that the captain's AI writes, with the check of it.</summary>
    Thought,

    /// <summary>A line that is spoken for this dive only and not kept, because an AI wrote it.</summary>
    Line,

    /// <summary>A mission that an AI designs from a wish.</summary>
    Mission,
}

/// <summary>How much of it one person gets in a day. A long evening stays below, and the levers and the ready lines have no limit.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Talk => 150,
        Costly.Thought => 400,
        Costly.Line => 400,
        _ => 12,
    };

    /// <summary>What a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.</summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Talk => "The microphone isn't ready. Try again in a moment.",
        Costly.Mission => "New missions can't be made right now. Try again later. You can still dive the ready ones.",
        _ => "The captain has only his standing orders right now.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Talk => "The captain has listened enough for today. You can still type to him.",
        Costly.Mission => "That's enough new missions for today. The ready ones are still here.",
        _ => "The captain has said all he had for today. His standing orders go on.",
    };
}
