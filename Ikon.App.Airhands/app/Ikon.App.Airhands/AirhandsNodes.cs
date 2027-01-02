/// <summary>The workshop and everything in it, drawn in the browser by frontend-node/src/lib/airhands.</summary>
public static class AirhandsNodes
{
    /// <summary>A finished piece to show: on a shelf, on its turntable, or after a challenge.</summary>
    /// <param name="Grains">The bytes Shape.ToBytes writes, as base64.</param>
    /// <param name="Label">What stands under it.</param>
    /// <param name="Color">The colour of the person it belongs to, or -1.</param>
    public sealed record Exhibit(string Key, string Grains, string Finish, string Label, string Note, int Color, bool IsFunniest);

    /// <summary>What a page shows.</summary>
    /// <param name="Scene">"bench", "shelf", "piece" (one piece of the shelf), "visit" (a piece somebody shared) or "results".</param>
    /// <param name="People">Seat and colour of everybody who shapes.</param>
    /// <param name="EndsInMs">Milliseconds until a challenge is over, when one is going on.</param>
    public sealed record Workshop(
        string Scene, int Me, IReadOnlyList<int> People, int Lump, string Finish, int FinishNo, string Stage, string Subject, int EndsInMs,
        IReadOnlyList<Exhibit> Exhibits, string Line, int LineNo, bool IsMuted, bool IsMenuOpen);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="onTell">Gets "pick:" and a key when somebody presses a piece on the shelf.</param>
    public static void ShowWorkshop(this UIView view, Workshop shop, Func<string, Task> onTell, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "airhands-workshop",
            new Dictionary<string, object?>
            {
                ["shop"] = JsonSerializer.Serialize(shop, Json),
                ["tellId"] = view.CreateAction<string>(args => onTell(args.Value ?? ""), unattended: true),
            },
            file: file,
            line: lineNumber);
}
