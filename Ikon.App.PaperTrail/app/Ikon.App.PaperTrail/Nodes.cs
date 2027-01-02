/// <summary>The whole screen, drawn in the browser by frontend-node/src/lib/papertrail.</summary>
public static class Nodes
{
    /// <param name="state">What this page shows of the person's own reports, from <see cref="PaperTrailApp"/>'s Show. Empty on a page opened by an approver's link.</param>
    /// <param name="picture">The open receipt's picture as a data URL, or empty.</param>
    /// <param name="review">On a page opened by an approver's link: the report as it was sent, or empty while it is read or when there is none.</param>
    /// <param name="reviewState">On such a page "loading", "shown", "gone" or "failed". Otherwise empty.</param>
    /// <param name="problem">What went wrong or was dropped, or null.</param>
    /// <param name="isCovered">A dialog is open over the page.</param>
    /// <param name="summary">A few words about what is on the page, for a reader that cannot see it.</param>
    /// <param name="onAct">What the person does, as a small JSON message.</param>
    public static void PaperTrail(this UIView view, string state, string picture, string review, string reviewState, string? problem, bool isCovered, string summary, Func<string, Task> onAct, [CallerFilePath] string file = "",
        [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "papertrail-desk",
            new Dictionary<string, object?>
            {
                ["state"] = state,
                ["picture"] = picture,
                ["review"] = review,
                ["reviewState"] = reviewState,
                ["problem"] = problem ?? "",
                ["isCovered"] = isCovered,
                ["content"] = summary,
                ["actId"] = view.CreateAction<string>(args => onAct(args.Value ?? "")),
            },
            file: file,
            line: lineNumber);
}
