/// <summary>The big screen and the phone's controls, drawn in the browser by frontend-node/src/lib/stampede. Both hear the game as messages, so their properties change only when the page's own animal does.</summary>
public static class HerdNodes
{
    /// <param name="mode">"front" for the page without a room, "host" for a big screen with sound, and "watch" for another big screen.</param>
    /// <param name="mine">The animal that the keys of this big screen steer, or null.</param>
    /// <param name="onOpen">Called once, when the page can receive messages.</param>
    public static void Stage(this UIView view, string mode, string code, Mine? mine, Func<Task> onOpen, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "stampede-stage",
            new Dictionary<string, object?>
            {
                ["mode"] = mode,
                ["code"] = code,
                ["place"] = mine is { Standing: Standing.In } ? mine.Place : -1,
                ["team"] = mine?.Team ?? 0,
                ["openId"] = view.CreateAction<string>(_ => onOpen(), unattended: true),
            },
            file: file,
            line: lineNumber);

    public static void Pad(this UIView view, Mine mine, Func<Task> onOpen, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "stampede-pad",
            new Dictionary<string, object?>
            {
                ["place"] = mine.Place,
                ["team"] = mine.Team,
                ["species"] = mine.Species,
                ["name"] = mine.Name ?? "",
                ["openId"] = view.CreateAction<string>(_ => onOpen(), unattended: true),
            },
            file: file,
            line: lineNumber);
}
