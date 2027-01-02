/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A call to the station.</summary>
    Call,

    /// <summary>One press of the button to talk, which a recognizer turns into words, with the check of those words.</summary>
    Press,

    /// <summary>Something typed on the air, with the check of it.</summary>
    Typed,

    /// <summary>An answer that the host's AI writes for a caller, with its check and its voice.</summary>
    Answer,

    /// <summary>A link between two pieces of music that the host's AI writes, with its check and its voice. Counted for one listener in turn.</summary>
    Link,
}

/// <summary>How much of it one person gets in a UTC day. The music and the host's ready lines have no limit.</summary>
public static class DailyLimit
{
    public static int Most(Costly what) => what switch
    {
        Costly.Call => 12,
        Costly.Press => 60,
        Costly.Typed => 60,
        Costly.Answer => 60,
        _ => 120,
    };

    /// <summary>
    /// What a person is told when the count could not be saved, so that they do not get what costs money. It is not the day that is used up.
    /// A link is counted for a listener who did nothing, so its reason is shown to nobody.
    /// </summary>
    public static string WhyNotCounted(Costly what) => what switch
    {
        Costly.Call => "The phone lines are down right now. Try again in a moment.",
        Costly.Press => "The microphone isn't ready. Try again in a moment.",
        Costly.Typed => "That didn't reach the studio. Try again in a moment.",
        _ => "The host has only her ready lines right now.",
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null. A link's reason is shown to nobody.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Call => "You have called enough for today. The station plays on.",
        Costly.Press => "The microphone has heard enough for today. You can still type.",
        Costly.Typed => "You have typed enough for today. The station plays on.",
        _ => "The host has only her ready lines for you today.",
    };
}
