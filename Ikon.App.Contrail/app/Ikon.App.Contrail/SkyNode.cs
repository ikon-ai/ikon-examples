/// <summary>The sky as a page shows it, drawn in the browser by frontend-node/src/lib/contrail.</summary>
public static class SkyNode
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Start(int Number, float X, float Y, float Z, float Yaw, float Speed, bool IsOnGround);

    private sealed record Named(int Id, string Name, int Color, bool IsComputer, bool IsHidden);

    /// <param name="placing">Counts how often the server has placed this aeroplane.</param>
    /// <param name="at">Where it placed it last.</param>
    /// <param name="people">Everybody in the sky. Somebody hidden is an aeroplane without a trail or a name.</param>
    /// <param name="isShared">Strangers meet here, so the trail of somebody who leaves fades soon.</param>
    /// <param name="canPhotograph">Shows the camera button.</param>
    /// <param name="isMenuOpen">A dialog is open, so the keys belong to it.</param>
    /// <param name="isOnAir">Somebody talks on the radio, so the engine goes quiet.</param>
    /// <param name="onPick">Somebody's name, aeroplane or trail was pressed.</param>
    /// <param name="onOpen">Called when the page can receive messages, and again when it was away.</param>
    public static void SkyView(this UIView view, int me, int placing, Fix at, IEnumerable<(int Id, string Name, int Color, bool IsComputer, bool IsHidden)> people, bool isShared, bool canPhotograph, bool isMenuOpen, bool isSoundOn, bool isOnAir, Func<Task> onOpen, Func<Task> onPhoto, Func<int, Task> onPick, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "contrail-sky",
            new Dictionary<string, object?>
            {
                ["me"] = me,
                ["start"] = JsonSerializer.Serialize(new Start(placing, at.X, at.Y, at.Z, at.Yaw, at.Speed, at.IsOnGround), Json),
                ["people"] = JsonSerializer.Serialize(people.Select(p => new Named(p.Id, p.IsHidden ? "" : p.Name, p.Color, p.IsComputer, p.IsHidden)), Json),
                ["isShared"] = isShared,
                ["canPhotograph"] = canPhotograph,
                ["isMenuOpen"] = isMenuOpen,
                ["isSoundOn"] = isSoundOn,
                ["isOnAir"] = isOnAir,
                ["openId"] = view.CreateAction<string>(_ => onOpen(), unattended: true),
                ["photoId"] = view.CreateAction<string>(_ => onPhoto()),
                ["pickId"] = view.CreateAction<int>(args => onPick(args.Value)),
            },
            file: file,
            line: lineNumber);
}
