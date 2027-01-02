/// <summary>What somebody is in a walk.</summary>
public enum Part
{
    /// <summary>Gets nothing of the walk: no list, no picture and no video.</summary>
    Nobody,

    /// <summary>Came by the link of a walk that its owner shares.</summary>
    Watcher,

    /// <summary>A second device of the owner, let in once by the code on the owner's screen. It can film.</summary>
    Helper,
    Owner,
}

/// <summary>Who gets what of a walk.</summary>
public static class Access
{
    public const int MostHelpers = 3;

    /// <summary>A walk is its owner's alone until the owner shares it.</summary>
    public static Part Of(string userId, string ownerId, IEnumerable<string> helpers, bool isShared) =>
        userId.Length > 0 && userId == ownerId ? Part.Owner : userId.Length > 0 && helpers.Contains(userId) ? Part.Helper : isShared ? Part.Watcher : Part.Nobody;

    /// <summary>The code on the owner's screen lets one more device film, once: the code is changed when it is used.</summary>
    public static bool LetsIn(string? shown, string key, int helpers) => key.Length > 0 && shown == key && helpers < MostHelpers;
}

/// <summary>What costs money, counted for each person and day.</summary>
public enum Use
{
    /// <summary>A walk begun.</summary>
    Walk,

    /// <summary>A walk through the sample flat.</summary>
    Sample,

    /// <summary>A minute of filming, in which the microphone is heard.</summary>
    Minute,

    /// <summary>A picture that the AI looks at, or a summary.</summary>
    Look,

    /// <summary>A line that is spoken on the filming phone for the owner.</summary>
    Line,

    /// <summary>A line that a watcher writes to the person filming. It is checked and then spoken.</summary>
    Note,

    /// <summary>A picture or a text that is checked before others see it.</summary>
    Check,
}

/// <summary>How much one person can use in a day, and how long things are kept.</summary>
public static class Limits
{
    /// <summary>A walk that nobody opened for this long is deleted.</summary>
    public static readonly TimeSpan KeptUnused = TimeSpan.FromDays(90);

    public static int ADay(Use use) => use switch
    {
        Use.Walk => 20,
        Use.Sample => 3,
        Use.Minute => 30,
        Use.Look => 500,
        Use.Line => 100,
        Use.Note => 30,
        Use.Check => 500,
        _ => 0,
    };

    /// <param name="countAfter">The person's count of the day with this use in it.</param>
    public static bool Allows(Use use, int countAfter) => countAfter <= ADay(use);

    public static string Enough(Use use) => use switch
    {
        Use.Walk => "That's enough walks for one day. Come back tomorrow.",
        Use.Sample => "That's enough sample walks for one day. Come back tomorrow.",
        Use.Note => "That's enough lines for one day.",
        _ => "That's all the filming for today. The list is kept, and you can film more tomorrow.",
    };
}
