using Strokes = System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<int>>;

/// <summary>The sounds. Each name is a sound in frontend-node/src/lib/ringer/sounds.ts.</summary>
public enum Sound
{
    Pop,
    Ding,
    Whoosh,
    Drumroll,
    Fooled,
    Caught,
    Start,
    Tada,
}

/// <summary>What the Ringer does. Each name is a pose in frontend-node/src/lib/ringer/actor.ts.</summary>
public enum Pose
{
    Idle,

    /// <summary>Reads what people are writing.</summary>
    Peek,

    /// <summary>Wears somebody's face.</summary>
    Face,

    /// <summary>Wears it and trembles.</summary>
    Hush,
    Proud,
    Sorry,
}

/// <param name="Voice">The address of the Ringer's words, spoken. It can come a moment after the sound.</param>
/// <param name="Words">What the Ringer says.</param>
/// <param name="Number">A new number plays it.</param>
public sealed record Cue(Sound Sound = Sound.Pop, string Voice = "", string Words = "", int Number = 0);

/// <summary>The parts that are drawn in the browser by frontend-node/src/lib/ringer.</summary>
public static class StageNodes
{
    /// <summary>The Ringer in 3D over the whole page, with the sounds. It stands where <see cref="Spot"/> is.</summary>
    public static void Stage(this UIView view, Pose pose, Cue cue, Strokes? face, string color, bool hasSound, bool hasMusic, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "ringer-stage",
            new Dictionary<string, object?>
            {
                ["pose"] = pose.ToString(),
                ["face"] = face == null ? "" : InkOf(face),
                ["color"] = color,
                ["cue"] = cue.Sound.ToString(),
                ["voice"] = cue.Voice,
                ["words"] = cue.Words,
                ["beat"] = cue.Number,
                ["sound"] = hasSound,
                ["music"] = hasMusic,
                ["content"] = cue.Words.Length > 0 ? $"The Ringer says: {cue.Words}" : "The Ringer",
            },
            style: ["pointer-events-none absolute inset-0 z-20"],
            file: file,
            line: lineNumber);

    /// <summary>Where the Ringer stands now: on the lower edge of this box, as tall as the box. Of several, the first one that is not hidden counts.</summary>
    public static void Spot(this UIView view, string[] style, string key = "spot") =>
        view.Box(style, key: key, props: new Dictionary<string, object> { ["data-ringer-spot"] = "true", ["aria-hidden"] = "true" });

    /// <param name="milliseconds">How long the drawing takes to draw itself. 0 shows it at once.</param>
    /// <param name="isBold">For a drawing that is shown small.</param>
    public static void Ink(this UIView view, string[] style, Strokes ink, string label, int milliseconds = 0, bool isBold = false, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode("ringer-ink", new Dictionary<string, object?> { ["ink"] = InkOf(ink), ["label"] = label, ["ms"] = milliseconds, ["bold"] = isBold, ["content"] = label }, key: key, style: style, file: file, line: lineNumber);

    /// <param name="onDone">Gets the strokes when the person presses the button.</param>
    public static void Pad(this UIView view, string[] style, string color, string done, bool isBusy, Func<Strokes, Task> onDone, string key, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "ringer-pad",
            new Dictionary<string, object?>
            {
                ["color"] = color,
                ["done"] = done,
                ["busy"] = isBusy,
                ["onDoneId"] = view.CreateAction<int[][]>(args => onDone([.. (args.Value ?? []).Select(IReadOnlyList<int> (s) => s ?? [])])),
                ["content"] = "Drawing pad",
            },
            key: key,
            style: style,
            file: file,
            line: lineNumber);

    private static string InkOf(Strokes ink) => JsonSerializer.Serialize(ink);
}
