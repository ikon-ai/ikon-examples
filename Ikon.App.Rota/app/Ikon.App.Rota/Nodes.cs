/// <summary>The whole screen, drawn in the browser by frontend-node/src/lib/rota.</summary>
public static class Nodes
{
    /// <param name="state">What this page shows, from <see cref="RotaApp"/>'s Show.</param>
    /// <param name="targets">What dropping the shift this page has picked up would do, cell by cell, or empty.</param>
    /// <param name="problem">What went wrong or was refused, or null.</param>
    /// <param name="isCovered">A dialog is open over the page.</param>
    /// <param name="summary">A few words about what is on the page, for a reader that cannot see it.</param>
    /// <param name="onAct">What the person does, as a small JSON message.</param>
    public static void Rota(this UIView view, string state, string targets, string? problem, bool isCovered, string summary, Func<string, Task> onAct, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "rota-board",
            new Dictionary<string, object?>
            {
                ["state"] = state,
                ["targets"] = targets,
                ["problem"] = problem ?? "",
                ["isCovered"] = isCovered,
                ["content"] = summary,
                ["actId"] = view.CreateAction<string>(args => onAct(args.Value ?? "")),
            },
            file: file,
            line: lineNumber);
}
