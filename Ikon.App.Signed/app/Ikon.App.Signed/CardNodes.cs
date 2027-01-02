/// <summary>What the browser draws itself: frontend-node/src/lib/signed.</summary>
public static class CardNodes
{
    /// <summary>What people do with the card just now.</summary>
    public enum Mode
    {
        /// <summary>The card lies on the table. Its pages can be turned, and it can sing.</summary>
        Look,

        /// <summary>The signer's own place on the page is large.</summary>
        Sign,

        /// <summary>The card is in its envelope.</summary>
        Wrapped,
    }

    /// <summary>The finished card of the first page.</summary>
    public static void ExampleCard(this UIView view, Action<UIView> content) =>
        view.AddNode("signed-example", new Dictionary<string, object?> { ["label"] = "A finished card for Nina, a night bus driver. It opens and sings" }, content: content, key: "card");

    /// <param name="me">The signature that this person may write on, or nothing.</param>
    /// <param name="whom">The name on the envelope, or nothing when this person must not know it yet.</param>
    /// <param name="canKeep">The card may be saved as a file.</param>
    /// <param name="isWriting">The panel for words is open.</param>
    /// <param name="content">The panel beside the card, or below it on a phone. The card stays clear of it.</param>
    /// <param name="onTell">Gets what somebody pressed on the card: "words", "draw" or "done".</param>
    /// <param name="key">Another key begins with an empty table, so that nothing of the card before stays on the page.</param>
    public static void Card(this UIView view, Mode mode, string me, string whom, bool canKeep, bool isWriting, bool isChecking, Func<string, Task> onTell, Action<UIView> content, string key = "card") =>
        view.AddNode("signed-card", new Dictionary<string, object?>
        {
            ["mode"] = mode.ToString().ToLowerInvariant(),
            ["me"] = me,
            ["whom"] = whom,
            ["canKeep"] = canKeep,
            ["isWriting"] = isWriting,
            ["isChecking"] = isChecking,
            ["tellId"] = view.CreateAction<string>(args => onTell(args.Value ?? ""), unattended: true),
        }, content: content, key: key);
}
