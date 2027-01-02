/// <summary>What the browser sends when a bar is pressed.</summary>
public sealed class PressData
{
    [JsonPropertyName("label")]
    public string Label { get; set; } = "";
}

/// <summary>The charts, drawn in the browser by frontend-node/src/lib/hunch.</summary>
public static class HunchNodes
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <param name="onPress">Null when a press on this chart picks nothing.</param>
    public static void HunchChart(this UIView view, Drawing drawing, string title, string unit, Func<string, Task>? onPress, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "hunch-chart",
            new Dictionary<string, object?>
            {
                ["drawing"] = JsonSerializer.Serialize(drawing, Json),
                ["title"] = title,
                ["unit"] = unit,
                ["pressId"] = onPress == null ? null : view.CreateAction<PressData>(args => onPress(args.Value.Label)),
            },
            file: file,
            line: lineNumber);
}
