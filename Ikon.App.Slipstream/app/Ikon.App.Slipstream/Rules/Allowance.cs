/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A track made from a wish.</summary>
    Track,

    /// <summary>A race that the commentator speaks in.</summary>
    Voice,

    /// <summary>A new name, which has to be checked.</summary>
    Name,
}

/// <summary>How much of it one person gets in a day. An evening with friends stays well below.</summary>
public static class Allowance
{
    public static int Most(Costly what) => what switch
    {
        Costly.Track => 30,
        Costly.Voice => 60,
        _ => 40,
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Track => "That was a lot of new tracks for one day. Come back tomorrow for more.",
        Costly.Voice => "The commentator has talked himself hoarse. He writes until tomorrow.",
        _ => "That is enough new names for today.",
    };
}
