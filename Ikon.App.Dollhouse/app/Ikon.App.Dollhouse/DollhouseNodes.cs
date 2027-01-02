/// <summary>What the browser sends when a piece is let go somewhere.</summary>
public sealed class MoveData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }
}

public sealed class ChooseData
{
    /// <summary>A piece, or null for none.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("room")]
    public int Room { get; set; }
}

public sealed class ViewData
{
    /// <summary>The room as the browser shows it, a JPEG in a data: URL.</summary>
    [JsonPropertyName("image")]
    public string Image { get; set; } = "";
}

/// <summary>The picture, drawn in the browser by frontend-node/src/lib/dollhouse.</summary>
public static class DollhouseNodes
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <param name="room">The room to stand in front of, or null for the whole house.</param>
    /// <param name="moves">Another value puts every piece where the house says, after a person moved one.</param>
    /// <param name="shoot">Another value asks for one picture of the room.</param>
    public static void DollhouseView(
        this UIView view,
        string house,
        int? room,
        string? chosen,
        bool editable,
        int moves,
        int shoot,
        Func<MoveData, Task> onMove,
        Func<ChooseData, Task> onChoose,
        Func<ViewData, Task> onView,
        string[]? style = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "dollhouse-view",
            new Dictionary<string, object?>
            {
                ["house"] = house,
                ["room"] = room,
                ["chosen"] = chosen,
                ["editable"] = editable,
                ["moves"] = moves,
                ["shoot"] = shoot,
                ["moveId"] = view.CreateAction<MoveData>(args => onMove(args.Value)),
                ["chooseId"] = view.CreateAction<ChooseData>(args => onChoose(args.Value)),
                ["viewId"] = view.CreateAction<ViewData>(args => onView(args.Value)),
            },
            style: style,
            file: file,
            line: lineNumber);

    /// <summary>The house as the picture needs it (HouseData in house.ts).</summary>
    public static string ToPicture(House house, IReadOnlyList<Layout> layouts) => JsonSerializer.Serialize(new
    {
        shell = new
        {
            Shell.Width, Shell.Depth, Shell.Height, Shell.WindowLeft, Shell.WindowRight, Shell.WindowSill, Shell.WindowTop, Shell.DoorBack, Shell.DoorFront, Shell.DoorHeight,
        },
        house.Outside,
        house.Evening,
        rooms = house.Rooms.Zip(layouts, (room, layout) => new
        {
            room.Wall,
            room.Floor,
            pieces = layout.Pieces.Select(p => new
            {
                p.Piece.Id, p.Piece.Kind, p.Piece.X, p.Piece.Y, p.Piece.Turn, p.Piece.Color, p.Bottom, p.On,
                size = new[] { p.Item.Width, p.Item.Height, p.Item.Depth },
                hangs = p.Item.Place is Place.Wall,
                bad = layout.Problems.Any(q => q.Pieces.Contains(p.Piece.Id)),
            }),
        }),
    }, Json);
}
