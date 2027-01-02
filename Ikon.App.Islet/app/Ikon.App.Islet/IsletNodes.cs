/// <summary>What the browser sends when a thing is pressed (no place) or dragged somewhere.</summary>
public sealed class TouchData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }
}

/// <summary>The two pictures drawn in the browser, by frontend-node/src/lib/islet: the island, and one painting on its own.</summary>
public static class IsletNodes
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <param name="onChoose">Called with a thing's id, or an empty string when the sea or the ground is pressed.</param>
    public static void IsletView(
        this UIView view,
        Island island,
        IReadOnlyList<(Thing Thing, Painting Painting)> things,
        string? chosen,
        bool night,
        Func<string, Task> onChoose,
        Func<string, int, int, Task> onMove,
        string[]? style = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        var props = new Dictionary<string, object?>
        {
            ["ground"] = JsonSerializer.Serialize(island.Ground, Json),
            ["things"] = JsonSerializer.Serialize(things.Select(t => new { t.Thing.Id, t.Thing.X, t.Thing.Y }), Json),
            ["chosen"] = chosen,
            ["night"] = night,
            ["chooseId"] = view.CreateAction<TouchData>(args => onChoose(args.Value.Id)),
            ["moveId"] = view.CreateAction<TouchData>(args => onMove(args.Value.Id, args.Value.X, args.Value.Y)),
        };

        // A picture is a prop of its own, so only a new or changed one is sent
        foreach (var (thing, painting) in things)
        {
            props[$"painting:{thing.Id}"] = JsonSerializer.Serialize(painting, Json);
        }

        view.AddNode("islet-view", props, style: style, file: file, line: line);
    }

    /// <param name="download">Change the number to have the browser save the painting as a sprite sheet.</param>
    public static void PaintingView(
        this UIView view,
        Painting painting,
        string[]? style = null,
        int download = 0,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0) =>
        view.AddNode(
            "islet-painting",
            new Dictionary<string, object?> { ["painting"] = JsonSerializer.Serialize(painting, Json), ["download"] = download },
            style: style,
            file: file,
            line: line);
}
