/// <summary>What costs and is counted for each person and day, in all their conversations together, before it is done.</summary>
public enum Costly
{
    /// <summary>Presses of a talk button. Each is counted when it begins and can't last longer than <see cref="Allowance.LongestPress"/>.</summary>
    Presses,

    /// <summary>Lines given to the translator, typed or said, and translations tried again.</summary>
    Lines,

    /// <summary>Characters that a voice speaks.</summary>
    Characters,

    /// <summary>New conversations opened without a code.</summary>
    Rooms,
}

/// <summary>How much of each one person gets in a day (UTC).</summary>
public static class Allowance
{
    /// <summary>A press is cut here, so that a held or stuck button can't listen for longer than was counted.</summary>
    public static readonly TimeSpan LongestPress = TimeSpan.FromSeconds(30);

    public static int Most(Costly what) => what switch
    {
        // A working day at a busy desk: a press every minute and a half for eight hours
        Costly.Presses => 300,

        // A press may try its words up to three times before they are settled, and a translation may be asked for twice
        Costly.Lines => 1000,

        // About 600 spoken lines. After that the lines are only shown
        Costly.Characters => 40_000,
        _ => 40,
    };

    /// <summary>The key of the words that tell a person which of the day's allowances is used up.</summary>
    public static string SaidWhenUsed(Costly what) => what switch
    {
        Costly.Presses => "micDayUsed",
        Costly.Characters => "voiceDayUsed",
        Costly.Rooms => "roomsUsed",
        _ => "dayUsed",
    };
}
