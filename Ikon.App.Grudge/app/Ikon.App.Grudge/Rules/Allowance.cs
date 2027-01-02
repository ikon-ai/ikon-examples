/// <summary>What costs money and is counted for each person and day.</summary>
public enum Costly
{
    /// <summary>A round in which he speaks and an AI plans his next form. One person pays for all in the arena.</summary>
    Round,

    /// <summary>An answer to something that the person said to him.</summary>
    Answer,

    /// <summary>A greeting that tells what the person did before.</summary>
    Greeting,

    /// <summary>A new name, which has to be checked.</summary>
    Name,
}

/// <summary>How much of it one person gets in a day. An evening with friends stays well below.</summary>
public static class Allowance
{
    public static int Most(Costly what) => what switch
    {
        Costly.Round => 100,
        Costly.Answer => 120,
        _ => 40,
    };

    /// <param name="used">How many they have used today, this one included.</param>
    /// <returns>Why they don't get this one, or null.</returns>
    public static string? WhyNot(Costly what, int used) => used <= Most(what) ? null : what switch
    {
        Costly.Round => "He has boasted himself hoarse. He writes until tomorrow.",
        Costly.Answer => "He has heard enough from you today. Come back tomorrow.",
        Costly.Name => "He has heard enough names for today.",
        _ => "He has greeted you enough for today.",
    };
}
