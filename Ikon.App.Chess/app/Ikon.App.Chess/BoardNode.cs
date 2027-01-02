using Chess;

public sealed class MovePayload
{
    [JsonPropertyName("uci")] public string Uci { get; set; } = "";
}

public sealed class HelpPayload
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
}

public sealed record BoardDemo(
    [property: JsonPropertyName("uci")] string Uci,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("line")] List<LineStep>? Line,
    [property: JsonPropertyName("label")] string? Label,
    [property: JsonPropertyName("why")] string? Why,
    // Open with the idea already named, for a line the person has just played rather than one to discover.
    [property: JsonPropertyName("seen")] bool Seen = false,
    // Whether the named idea is a good one; null leaves it to the kind of idea.
    [property: JsonPropertyName("good")] bool? Good = null);

public static class ChessBoardExtensions
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    // The board is a custom React node (frontend-node/src/lib/chess-board); every interaction that only
    // looks at the analysis runs in the browser, and only a played move or a request for a new line comes back here.
    public static void ChessBoard(
        this UIView view,
        string fen,
        string summary,
        bool whiteAtBottom = true,
        bool interactive = false,
        string help = "full",
        string theme = "night",
        bool lines = true,
        bool glow = true,
        string? packJson = null,
        string? lastMove = null,
        IReadOnlyList<Arrow>? marks = null,
        BoardDemo? demo = null,
        string? demoKey = null,
        bool tryFirst = false,
        bool centred = false,
        Func<string, Task>? onMove = null,
        Func<string, Task>? onHelp = null,
        string[]? style = null,
        string? key = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        var onMoveId = onMove is null ? null : view.CreateAction<MovePayload>(args => onMove(args.Value.Uci));
        var onHelpId = onHelp is null ? null : view.CreateAction<HelpPayload>(args => onHelp(args.Value.Kind));

        view.AddNode(
            "chess-board",
            new Dictionary<string, object?>
            {
                ["fen"] = fen,
                ["orientation"] = whiteAtBottom ? "white" : "black",
                ["interactive"] = interactive,
                ["help"] = help,
                ["theme"] = theme,
                ["lines"] = lines,
                ["glow"] = glow,
                ["pack"] = packJson,
                ["lastMove"] = lastMove,
                ["marks"] = marks is { Count: > 0 } ? ToJson(marks) : null,
                ["demo"] = demo is null ? null : ToJson(demo),
                ["demoKey"] = demoKey,
                ["tryFirst"] = tryFirst,
                // On a wide screen the board sits in the middle, its side panel beside it.
                ["centred"] = centred,
                ["onMoveId"] = onMoveId,
                ["onHelpId"] = onHelpId,
                // What `ikon browse` observe prints for the board, and the board's accessible name.
                ["content"] = summary,
            },
            key: key,
            style: style,
            file: file,
            line: line);
    }
}
