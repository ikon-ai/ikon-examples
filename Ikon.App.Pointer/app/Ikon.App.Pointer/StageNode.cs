/// <summary>The screen with the pointer on it, drawn in the browser by frontend-node/src/lib/pointer.</summary>
public static class StageNode
{
    /// <param name="isFriend">Watches somebody else's screen, and may point at it.</param>
    /// <param name="canSave">There is at least one step to make a guide of.</param>
    /// <param name="onAsk">A question typed in the small window.</param>
    /// <param name="content">What is on the stage, for people and agents that read the page as text.</param>
    public static void Stage(this UIView view, string[] style, bool isFriend, bool canSave, string content, Func<string, Task> onAsk, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("pointer-stage", new Dictionary<string, object?> { ["isFriend"] = isFriend, ["canSave"] = canSave, ["content"] = content, ["onAskId"] = view.CreateAction<string>(args => onAsk(args.Value ?? "")) }, key: key, style: style, file: file, line: line);

    /// <summary>The gloved hand, as a sign.</summary>
    public static void Hand(this UIView view, string[] style, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("pointer-hand", new Dictionary<string, object?>(), style: style, file: file, line: line);
}
