/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>Colour, a name and a remark for a lump.</summary>
    Glaze,

    /// <summary>The guesses at the end of a challenge.</summary>
    Guess,

    /// <summary>A press of the talk button, whose sound is turned into words.</summary>
    Talk,
}

/// <summary>How much of it one person gets in a day. An evening with friends stays well below.</summary>
public static class Allowance
{
    public static int Most(Costly what) => what switch { Costly.Glaze => 40, Costly.Talk => 60, _ => 12 };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) =>
        used <= Most(what) ? null : what == Costly.Glaze ? "That was a lot of colour for one day. Come back tomorrow for more." : what == Costly.Talk ? "That was a lot of talking for one day. You can still type what it is." : "That is enough challenges for today.";
}
