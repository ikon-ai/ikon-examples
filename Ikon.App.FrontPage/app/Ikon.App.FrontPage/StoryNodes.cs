/// <summary>What the browser sends when a figure's rows are asked for: the story and wording it shows, the figure, and which number of its working.</summary>
public sealed class RowsAsk
{
    [JsonPropertyName("story")]
    public string Story { get; set; } = "";

    [JsonPropertyName("version")]
    public int Version { get; set; }

    [JsonPropertyName("fact")]
    public string Fact { get; set; } = "";

    [JsonPropertyName("term")]
    public int Term { get; set; }
}

/// <summary>The story and the page that waits for one, drawn in the browser by frontend-node/src/lib/frontpage.</summary>
public static class StoryNodes
{
    /// <param name="json">The story (Press/Story.cs).</param>
    /// <param name="version">Which wording of the story this is. The browser sends it back with every press.</param>
    /// <param name="hasRows">Whether this reader may see the rows behind a figure.</param>
    /// <param name="rows">The rows that were asked for last, or nothing.</param>
    public static void FrontPageStory(this UIView view, Story story, string json, string id, int version, bool hasRows, string rows, Func<RowsAsk, Task> onRows, string? key = null) =>
        view.AddNode(
            "frontpage-story",
            new Dictionary<string, object?>
            {
                ["story"] = json,
                ["id"] = id,
                ["version"] = version,
                ["hasRows"] = hasRows,
                ["rows"] = rows,
                ["rowsId"] = view.CreateAction<RowsAsk>(args => onRows(args.Value)),
                ["content"] = string.Join("\n", story.Words().Take(40)),
            },
            key: key);

    /// <param name="stage">"Reading" or "Writing".</param>
    /// <param name="found">The titles of what the desk has found so far.</param>
    public static void FrontPageWait(this UIView view, string name, string stage, IReadOnlyList<string> found) =>
        view.AddNode(
            "frontpage-wait",
            new Dictionary<string, object?>
            {
                ["name"] = name,
                ["stage"] = stage,
                ["found"] = string.Join('\n', found),
                ["content"] = $"{stage} {name}",
            },
            key: "wait");
}
