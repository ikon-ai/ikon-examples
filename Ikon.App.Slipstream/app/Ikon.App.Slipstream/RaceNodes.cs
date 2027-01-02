/// <summary>The race and the pictures of tracks, drawn in the browser by frontend-node/src/lib/slipstream.</summary>
public static class RaceNodes
{
    // Names and colours only: a user's id is not for the others
    private sealed record SeatData(int Number, int Client, string Name, string Driver);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="screen">"own" for a page with its own car, "stage" for the big screen and "wheel" for a phone that is a wheel.</param>
    /// <param name="isMenuOpen">A dialog is open, so the keys belong to it.</param>
    /// <param name="onOpen">Called once, when the page can receive messages.</param>
    public static void Race(this UIView view, Track track, Heat heat, int me, string screen, bool isMenuOpen, Func<Task> onOpen, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "slipstream-race",
            new Dictionary<string, object?>
            {
                ["track"] = TrackRules.ToJson(track),
                ["seats"] = JsonSerializer.Serialize(heat.Seats.Select(s => new SeatData(s.Number, s.Client, s.Name, s.Driver.ToString().ToLowerInvariant())), Json),
                ["phase"] = heat.Phase.ToString().ToLowerInvariant(),
                ["race"] = heat.Race,
                ["laps"] = HeatRules.Laps,
                ["me"] = me,
                ["screen"] = screen,
                ["isMenuOpen"] = isMenuOpen,
                ["openId"] = view.CreateAction<string>(_ => onOpen(), unattended: true),
            },
            file: file,
            line: lineNumber);

    /// <summary>The course of a track, drawn small in its own colours.</summary>
    public static void TrackMap(this UIView view, Track track, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "slipstream-map",
            new Dictionary<string, object?>
            {
                ["points"] = track.Points.SelectMany(p => new[] { p.X, p.Z }).ToArray(),
                ["ground"] = track.Ground.Color,
                ["sky"] = track.Sky.Horizon,
                ["road"] = track.Road.Color,
                ["line"] = track.Walls.Stripe,
            },
            file: file,
            line: lineNumber);
}
