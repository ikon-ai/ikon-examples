/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>Something said to somebody down there, which an AI answers.</summary>
    Talk,

    /// <summary>What an AI writes without being asked.</summary>
    Thought,

    /// <summary>A line that is spoken and has no sound file.</summary>
    Voice,

    /// <summary>A new name, which has to be checked.</summary>
    Name,
}

/// <summary>How much of it one person gets in a day. An evening with friends stays well below.</summary>
public static class Allowance
{
    public static int Most(Costly what) => what switch
    {
        Costly.Talk => 300,
        Costly.Thought => 200,
        Costly.Voice => 600,
        _ => 40,
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Name => "That is enough new names for today.",
        _ => "They have talked themselves tired and will answer again tomorrow. Your hands still work.",
    };
}
