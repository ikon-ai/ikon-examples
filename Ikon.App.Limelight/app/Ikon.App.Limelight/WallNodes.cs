/// <summary>The sounds of the wall. The names are those in sounds.ts.</summary>
public enum Sound
{
    None,
    Join,
    Question,
    Reveal,
    Win,
}

/// <summary>Something that happens on the wall once.</summary>
/// <param name="Word">Lit up in bulbs in place of the face for a moment. Empty for the face only.</param>
/// <param name="Beat">A new number plays it.</param>
public sealed record Sign(string Word = "", Sound Sound = Sound.None, int Beat = 0);

/// <summary>What the face does.</summary>
public enum Mood
{
    Idle,
    Thinking,
    Asking,
    Cheering,
}

/// <summary>The wall of light bulbs with the host's face, drawn in the browser by frontend-node/src/lib/limelight.</summary>
public static class WallNodes
{
    /// <param name="left">Seconds left to answer, or null when no time runs.</param>
    /// <param name="seconds">Seconds there were to begin with.</param>
    public static void Wall(this UIView view, Mood mood, Sign sign, double? left, int seconds, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "bulb-wall",
            new Dictionary<string, object?>
            {
                ["mood"] = mood.ToString().ToLowerInvariant(),
                ["word"] = sign.Word,
                ["sound"] = sign.Sound.ToString().ToLowerInvariant(),
                ["beat"] = sign.Beat,
                ["left"] = left ?? -1,
                ["seconds"] = seconds,
            },
            file: file,
            line: lineNumber);
}
