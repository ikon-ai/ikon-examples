/// <summary>What the browser sends when it has a picture of a finished figure.</summary>
public sealed class PictureData
{
    [JsonPropertyName("who")]
    public string Who { get; set; } = "";

    [JsonPropertyName("picture")]
    public string Picture { get; set; } = "";
}

/// <summary>What the figure on the table shows.</summary>
/// <param name="Beat">A new number plays the gesture again.</param>
public sealed record Act(Mood Mood = Mood.Calm, Gesture Gesture = Gesture.None, int Beat = 0);

/// <summary>The figure, moulded, moved and drawn in the browser by frontend-node/src/lib/golem.</summary>
public static class GolemNodes
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="making">Shows a figure that is being worked on.</param>
    /// <param name="speaking">Leaves room for its words under the figure.</param>
    public static void Golem(this UIView view, Figure figure, Act act, bool making, bool listening, bool speaking, Func<PictureData, Task> onPicture, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "golem",
            new Dictionary<string, object?>
            {
                ["who"] = figure.Id,
                ["label"] = figure.Name.Length > 0 ? $"{figure.Name}, a clay figure" : "A lump of clay",
                ["parts"] = JsonSerializer.Serialize(Clay.ReadAll(figure.Parts), Json),
                ["face"] = Clay.ReadFace(figure.Face) is { } face ? JsonSerializer.Serialize(face, Json) : "",
                ["paper"] = Clay.Paper(figure.Paper) ?? Figure.Raw.Paper,
                ["mood"] = act.Mood.ToString().ToLowerInvariant(),
                ["gesture"] = act.Gesture.ToString().ToLowerInvariant(),
                ["beat"] = act.Beat,
                ["making"] = making,
                ["listening"] = listening,
                ["speaking"] = speaking,
                ["wantsPicture"] = figure.Id.Length > 0 && (figure.Picture.Length == 0 || figure.IsPictureOld) && !making,
                ["pictureId"] = view.CreateAction<PictureData>(args => onPicture(args.Value)),
            },
            file: file,
            line: lineNumber);
}
