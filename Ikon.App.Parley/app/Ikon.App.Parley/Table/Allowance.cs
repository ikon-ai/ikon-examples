/// <summary>What costs and is counted for each person and day, at all their tables together, before it is done.</summary>
public enum Costly
{
    /// <summary>Seconds of sound sent to the recognizer.</summary>
    Seconds,

    /// <summary>Lines said, each counted once for every language it is put into. The check of the line is part of it.</summary>
    Lines,

    /// <summary>Characters that a voice speaks, for every listener's language.</summary>
    Characters,

    /// <summary>Lines that the AI guests write in answer to the person.</summary>
    GuestLines,

    /// <summary>Names that are checked.</summary>
    Names,

    /// <summary>New tables.</summary>
    Tables,
}

/// <summary>How much of each one person gets in a day (UTC).</summary>
public static class Allowance
{
    public static int Most(Costly what) => what switch
    {
        // A long dinner. A microphone that hears no words is turned off after a while, so most of this is talk
        Costly.Seconds => 120 * 60,

        // 250 lines at a table of three languages
        Costly.Lines => 500,

        // About 120 spoken lines at a table of three languages. After that the lines are only shown
        Costly.Characters => 30_000,
        Costly.GuestLines => 150,
        Costly.Names => 30,
        _ => 20,
    };

    /// <param name="languages">The languages a line is put into. A line that needs none is still checked, and counts as one.</param>
    public static int LinesFor(int languages) => Math.Max(1, languages);

    /// <param name="used">What the person has used of it today.</param>
    /// <returns>What they have used with this, or null when the day has no room for it. Nothing is counted then.</returns>
    public static int? After(Costly what, int used, int amount) => amount < 0 || used + (long)amount > Most(what) ? null : used + amount;

    /// <summary>The key of the words that tell a person which of the day's allowances is used up.</summary>
    public static string SaidWhenUsed(Costly what) => what switch
    {
        Costly.Seconds => "micDayUsed",
        Costly.Characters => "voiceDayUsed",
        Costly.Names => "namesUsed",
        Costly.Tables => "tables",
        _ => "dayUsed",
    };
}
