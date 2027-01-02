public enum Deal
{
    None,

    [Description("He begins the next fight slowly")]
    GentleStart,

    [Description("He leaves the lipsticks standing in the next fight")]
    SparesPillars,
}

/// <summary>What talking to the boss can change. An AI words his answer and proposes, and these rules decide.</summary>
public static class Temper
{
    public const int Limit = 3;

    // One person's words move him by one step, and he hears each person so many times between two fights
    private const int LongestStep = 1;
    public const int TalksEach = 4;

    /// <summary>His mood after something was said to him.</summary>
    public static int After(int mood, int change) => Math.Clamp(mood + Math.Clamp(change, -LongestStep, LongestStep), -Limit, Limit);

    /// <summary>He makes one promise for each fight, and only when somebody has flattered him first.</summary>
    public static Deal Grant(Deal asked, int mood, Deal already) => already == Deal.None && mood >= 1 && Enum.IsDefined(asked) ? asked : Deal.None;

    public static string? Show(int mood) => mood switch
    {
        >= 2 => "Flattered. The Duke will pose longer",
        1 => "Pleased",
        -1 => "Annoyed",
        <= -2 => "Furious. The Duke will be quicker",
        _ => null,
    };
}
