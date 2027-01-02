public sealed class WindowData
{
    /// <summary>The number of a room.</summary>
    [JsonPropertyName("room")]
    public string Room { get; set; } = "";
}

/// <summary>The hotel by night, drawn in the browser by frontend-node/src/lib/lodge.</summary>
public static class LodgeNode
{
    /// <param name="rooms">Every room's number and who sleeps there: nobody, others or you.</param>
    /// <param name="chosen">The room whose window is marked, or null.</param>
    /// <param name="answering">The light in the reception is on.</param>
    /// <param name="sauna">The person has the sauna that night.</param>
    /// <param name="aurora">The person is out to see the northern lights that night.</param>
    public static void Lodge(
        this UIView view,
        IReadOnlyDictionary<string, string> rooms,
        string? chosen,
        bool answering,
        bool sauna,
        bool aurora,
        Func<WindowData, Task> onChoose,
        string[]? style = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "lodge",
            new Dictionary<string, object?>
            {
                ["rooms"] = JsonSerializer.Serialize(rooms),
                ["chosen"] = chosen,
                ["answering"] = answering,
                ["sauna"] = sauna,
                ["aurora"] = aurora,
                ["chooseId"] = view.CreateAction<WindowData>(args => onChoose(args.Value)),
            },
            style: style,
            file: file,
            line: lineNumber);
}
