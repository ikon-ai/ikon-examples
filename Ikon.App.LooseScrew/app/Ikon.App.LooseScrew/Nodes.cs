/// <summary>The whole screen, drawn in the browser by frontend-node/src/lib/loosescrew.</summary>
public static class Nodes
{
    /// <param name="state">What this page shows of the person's own job, from <see cref="LooseScrewApp"/>'s Show. Empty on a page opened by a card's link.</param>
    /// <param name="card">On a page opened by a card's link: the card, or empty while it is read or when there is none.</param>
    /// <param name="cardState">On such a page "loading", "shown", "gone" or "failed". Otherwise empty.</param>
    /// <param name="heard">What the app made of the last piece of sound from this page.</param>
    /// <param name="problem">What went wrong or was dropped, or null.</param>
    /// <param name="isMenuOpen">A dialog is open, so the page sends no sound and takes no keys.</param>
    /// <param name="summary">A few words about what is on the page, for a reader that cannot see it.</param>
    /// <param name="onAct">What the person does, as a small JSON message.</param>
    public static void LooseScrew(this UIView view, string state, string card, string cardState, string heard, string? problem, bool isMenuOpen, bool isMuted, string summary, Func<string, Task> onAct, [CallerFilePath] string file = "",
        [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "loosescrew-bench",
            new Dictionary<string, object?>
            {
                ["state"] = state,
                ["card"] = card,
                ["cardState"] = cardState,
                ["heard"] = heard,
                ["problem"] = problem ?? "",
                ["isMenuOpen"] = isMenuOpen,
                ["isMuted"] = isMuted,
                ["content"] = summary,
                ["actId"] = view.CreateAction<string>(args => onAct(args.Value ?? "")),
            },
            file: file,
            line: lineNumber);
}
