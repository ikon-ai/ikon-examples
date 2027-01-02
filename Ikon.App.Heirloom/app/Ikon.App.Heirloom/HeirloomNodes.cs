/// <summary>The two things on a page that the browser has to do itself, drawn by frontend-node/src/lib/heirloom.</summary>
public static class HeirloomNodes
{
    /// <summary>A button that opens the browser's own print dialog for the page it is on.</summary>
    public static void PrintButton(this UIView view, string[] style, string text) =>
        view.AddNode("heirloom-print", new Dictionary<string, object?> { ["text"] = text }, style: style);

    /// <summary>Sentences that fade in one after another, for the first page.</summary>
    /// <param name="quotes">What is shown, in turn.</param>
    /// <param name="by">Whose words they are.</param>
    /// <param name="label">What a screen reader says of them, in the page's language.</param>
    public static void Murmur(this UIView view, string[] style, IReadOnlyList<string> quotes, string by, string label) =>
        view.AddNode("heirloom-murmur", new Dictionary<string, object?> { ["quotes"] = string.Join('\n', quotes), ["by"] = by, ["content"] = label }, style: style);
}
