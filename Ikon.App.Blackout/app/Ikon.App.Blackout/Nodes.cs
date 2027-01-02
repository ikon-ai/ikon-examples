/// <summary>The whole screen of the game, drawn in the browser by frontend-node/src/lib/blackout.</summary>
public static class Nodes
{
    /// <param name="state">What this page shows, from <see cref="BlackoutApp"/>'s Show.</param>
    /// <param name="escapes">How often this person has got out.</param>
    /// <param name="best">The most seconds they ever had left.</param>
    /// <param name="problem">The message the page shows about what went wrong, or null. A new one ends the wait for a scan.</param>
    /// <param name="isMenuOpen">A dialog is open, so the stage takes no keys.</param>
    /// <param name="onAct">What the person does, as a small JSON message.</param>
    public static void Blackout(this UIView view, string state, int escapes, int best, string? problem, bool isMenuOpen, Func<string, Task> onAct, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "blackout-room",
            new Dictionary<string, object?>
            {
                ["state"] = state,
                ["escapes"] = escapes,
                ["best"] = best,
                ["problem"] = problem ?? "",
                ["isMenuOpen"] = isMenuOpen,
                ["content"] = "A dark room seen by torchlight, with a clock, locks to open and clues.",
                ["actId"] = view.CreateAction<string>(args => onAct(args.Value ?? "")),
            },
            file: file,
            line: lineNumber);
}
