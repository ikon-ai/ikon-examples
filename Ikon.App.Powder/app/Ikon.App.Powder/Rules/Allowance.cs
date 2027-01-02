/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A mountain made from a wish.</summary>
    Mountain,

    /// <summary>A new name, which has to be checked.</summary>
    Name,
}

/// <summary>How much of it one person gets in a day. An evening with friends stays well below.</summary>
public static class Allowance
{
    public static int Most(Costly what) => what == Costly.Mountain ? 30 : 40;

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) =>
        used <= Most(what) ? null : what == Costly.Mountain ? "That was a lot of new mountains for one day. Come back tomorrow for more." : "That is enough new names for today.";
}
