/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>An answer of the AI: to a wish, or its ideas for a tune that was hummed.</summary>
    Answer,

    /// <summary>A song that is kept. Its name has to be checked.</summary>
    Keep,
}

/// <summary>How much of it one person gets in a day. An evening with friends stays well below.</summary>
public static class Allowance
{
    public static int Most(Costly what) => what == Costly.Answer ? 300 : 60;

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) =>
        used <= Most(what) ? null : what == Costly.Answer ? "That is a lot of wishes for one day. Simple ones like \"faster\" still work." : "You have kept a lot of tunes today. Come back tomorrow for more.";
}
