/// <summary>The workshop floor in 3D, drawn in the browser by frontend-node/src/lib/sawdust.</summary>
public static class FloorNode
{
    /// <param name="speed">Factory minutes in a second, for the machines' pace.</param>
    public static void Floor(this UIView view, Factory factory, int speed, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "sawdust-floor",
            new Dictionary<string, object?>
            {
                ["content"] = string.Join(", ", factory.Stations.Select((s, i) => $"{(Station)i} {(factory.IsDown((Station)i) ? "down" : s.At == null ? "idle" : "working")}, {s.Waiting.Count} waiting")),
                ["floor"] = JsonSerializer.Serialize(new
                {
                    speed,
                    paint = (int)factory.PaintOn,
                    stock = Enum.GetValues<Material>().Select(m => factory.Stock[m]),
                    stations = factory.Stations.Select((s, i) => new
                    {
                        down = factory.IsDown((Station)i) ? Clock.Text(s.BackAt) : null,
                        done = s.At == null ? 0 : s.Takes == 0 ? 1 : 1 - s.Left / (double)s.Takes,
                        at = Look(factory, s.At),
                        waiting = s.Waiting.Select(p => Look(factory, p)),
                    }),
                }, Json),
            },
            file: file,
            line: lineNumber);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static int[]? Look(Factory factory, Piece? piece) =>
        piece != null && factory.Find(piece.Order) is { } order ? [piece.Id, (int)order.Product, (int)order.Paint] : null;
}
