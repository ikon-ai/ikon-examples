public static class PreviewNode
{
    public const string NodeType = "agora-preview";

    // A page the AI wrote, shown in a sandboxed frame that keeps its scripts from reaching the app and from loading
    // or sending anything (preview-frame.tsx says how far that holds). The page comes from MadePage.Clean. A draft
    // is shown while it is written, and nothing in it runs.
    /// <param name="three">The page is a 3D game: the frame gives it three.js, which it cannot load itself.</param>
    public static void Preview(this UIView view, string html, string title, string draft = "", bool three = false, string[]? style = null, string? key = null)
    {
        view.AddNode(NodeType, new Dictionary<string, object?>
        {
            ["html"] = html,
            ["title"] = title,
            ["draft"] = draft,
            ["three"] = three,
            ["content"] = draft.Length > 0 ? $"{title}, being made" : $"A working page: {title}",
        }, style: style, key: key);
    }
}
