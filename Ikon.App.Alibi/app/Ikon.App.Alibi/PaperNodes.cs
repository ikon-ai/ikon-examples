/// <summary>The suspects and the things, cut from paper in the browser by frontend-node/src/lib/alibi.</summary>
public static class PaperNodes
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() } };

    /// <param name="voice">The audio slot whose words move the mouth.</param>
    /// <param name="gaze">-1 to look to the left of the page, 1 to the right, and 0 at the person in front of it.</param>
    /// <param name="torn">A higher number than before tears the figure.</param>
    public static void Suspect(this UIView view, string[] style, Look look, Mood mood, string voice, int torn, double gaze = 0, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode("suspect", new Dictionary<string, object?> { ["look"] = JsonSerializer.Serialize(look, Json), ["mood"] = mood.ToString(), ["voice"] = voice, ["torn"] = torn, ["gaze"] = gaze },
            key: key, style: style, file: file, line: lineNumber);

    public static void Face(this UIView view, string[] style, Look look, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode("face", new Dictionary<string, object?> { ["look"] = JsonSerializer.Serialize(look, Json) }, key: key, style: style, file: file, line: lineNumber);

    public static void Thing(this UIView view, string[] style, ThingKind kind, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode("thing", new Dictionary<string, object?> { ["kind"] = kind.ToString() }, key: key, style: style, file: file, line: lineNumber);
}
