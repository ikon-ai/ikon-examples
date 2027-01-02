/// <summary>What costs money and is counted per person and day.</summary>
public enum Use
{
    /// <summary>A message: its check, the reading of the room, and the AI's answer with its own check.</summary>
    Message,

    /// <summary>One version of a made thing, or one written text, with its check.</summary>
    Version,

    /// <summary>A name the person typed, which is checked.</summary>
    Name,

    /// <summary>The check of a name the person already had when they joined a room.</summary>
    Join,
}

/// <summary>How much one person may use in a day. The numbers are chosen so that a long evening fits and a day costs a few credits at worst.</summary>
public static class Allowance
{
    /// <summary>Things being made at the same time in one room.</summary>
    public const int WorksAtOnce = 2;

    /// <summary>The longest answer one version may be, in tokens. A game of 600 lines with the thinking before it is about half of it.</summary>
    public const int VersionTokens = 24000;

    public static int Most(Use use) => use switch
    {
        Use.Message => 150,
        Use.Version => 6,
        Use.Name => 5,
        _ => 60,
    };

    /// <param name="used">How many the person has used today, this one included.</param>
    /// <returns>Why the person doesn't get it today, or null.</returns>
    public static string? WhyNot(Use use, int used) => used > Most(use) ? Enough(use) : null;

    /// <summary>What a person is told when a day of one kind is used up. It names the kind. For a version the caller puts the person's name in front.</summary>
    public static string Enough(Use use) => use switch
    {
        Use.Message => $"You have sent the {Most(Use.Message)} messages one day allows, so this one was not sent. Everything made stays open, and you can go on tomorrow.",
        Use.Version => $"has had the {Most(Use.Version)} versions made that one day allows. Everything made stays open, and it can go on tomorrow.",
        Use.Name => "You have changed your name as often as one day allows. Try again tomorrow.",
        _ => "",
    };

    /// <returns>Why nothing more can be started in the room now, or null.</returns>
    public static string? WhyNotStart(int running) =>
        running >= WorksAtOnce ? $"Not started: {WorksAtOnce} things are being made already. Wait for one to finish, or ask people whether to stop one." : null;
}
