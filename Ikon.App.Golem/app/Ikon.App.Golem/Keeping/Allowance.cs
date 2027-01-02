/// <summary>What costs something, and is counted for each person each day.</summary>
public enum Use
{
    /// <summary>A figure is modelled and says its first words.</summary>
    Make,

    /// <summary>A figure answers aloud, and perhaps changes its clay.</summary>
    Talk,

    /// <summary>A figure is checked for a link.</summary>
    Share,
}

/// <summary>How much one person may have the AIs do in a day. A day is a UTC day.</summary>
public static class Allowance
{
    public static int Most(Use use) => use switch
    {
        Use.Make => 30,
        Use.Talk => 200,
        _ => 20,
    };

    public static string Enough(Use use) => use switch
    {
        Use.Make => "That's all the clay for today. Your figures are still here, and there is more tomorrow.",
        Use.Talk => "The figures have talked enough for today. They are still here, and they talk again tomorrow.",
        _ => "That's enough links for today. Share again tomorrow.",
    };
}
