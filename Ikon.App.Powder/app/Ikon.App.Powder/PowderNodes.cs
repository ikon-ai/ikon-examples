/// <summary>The mountain and everything that happens on it, drawn in the browser by frontend-node/src/lib/powder.</summary>
public static class PowderNodes
{
    // Names and colours only: a user's id is not for the others
    private sealed record RiderData(int Client, string Name, int Color, string Stage, int Ride, Result? Last);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="isMenuOpen">A dialog is open, so the keys belong to it.</param>
    /// <param name="onTell">Gets "open" when the slope can receive messages, "ready" when the person is ready to start, and "stop" when they give up.</param>
    /// <param name="place">The place of this person's last ride among everybody's best, or null when it is not known yet.</param>
    public static void Slope(this UIView view, Mountain mountain, Race race, int me, int? place, bool isBest, bool isMenuOpen, Func<string, Task> onTell, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "powder-slope",
            new Dictionary<string, object?>
            {
                ["mountain"] = MountainRules.ToJson(mountain),
                ["riders"] = JsonSerializer.Serialize(race.Riders.Select(r => new RiderData(r.Client, r.Name, r.Color, r.Stage.ToString().ToLowerInvariant(), r.Ride, r.Last)), Json),
                ["me"] = me,
                ["place"] = place ?? 0,
                ["isBest"] = isBest,
                ["isMenuOpen"] = isMenuOpen,
                ["tellId"] = view.CreateAction<string>(args => onTell(args.Value ?? ""), unattended: true),
            },
            file: file,
            line: lineNumber);
}
