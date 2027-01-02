/// <summary>What costs something, and is counted for each person each day.</summary>
public enum Use
{
    /// <summary>One try of the cheat writer. A wish takes one, and up to three when a cheat fails its trial.</summary>
    Write,

    /// <summary>One press of the microphone, whose words are recognised.</summary>
    Talk,

    /// <summary>One check of a world before it gets a link.</summary>
    Share,
}

/// <summary>How much one person may have the AIs do in a day. A day is a UTC day.</summary>
public static class Allowance
{
    public static int Most(Use use) => use switch
    {
        Use.Write => 100,
        Use.Talk => 100,
        _ => 20,
    };

    public static string Enough(Use use) => use switch
    {
        Use.Write => "That's all the cheating for today. Your cheats still work, and there are new ones tomorrow.",
        Use.Talk => "You have used the microphone as often as you can today. You can still type.",
        _ => "That's enough links for today. Share again tomorrow.",
    };
}
