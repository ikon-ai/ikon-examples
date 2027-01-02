/// <summary>The meadow, the drawing pad and the camera, which the browser draws itself (frontend-node/src/lib/meadow).</summary>
public static class MeadowNodes
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>What every creature is doing and saying at a moment on the meadow's clock.</summary>
    public static string SceneOf(IEnumerable<Move> moves, IEnumerable<DoodlebeastApp.Said> said, double now) => JsonSerializer.Serialize(new
    {
        Now = Math.Round(now, 3),
        Moves = moves.OrderBy(m => m.Id, StringComparer.Ordinal).Select(m => new
        {
            m.Id,
            m.Doing,
            From = new[] { Round(m.FromX), Round(m.FromY), Round(m.FromHeight) },
            To = new[] { Round(m.ToX), Round(m.ToY), Round(m.Height) },
            Start = Math.Round(m.Start, 3),
            End = Math.Round(m.End, 3),
            m.With,
        }),
        Said = said.Select(s => new { s.Id, s.Text, At = Math.Round(s.At, 3), Until = Math.Round(s.Until, 3) }),
    }, Json);

    /// <summary>The creatures as a page draws them: the picture, the puppet and the voice, without who drew them.</summary>
    public static string BeastsOf(IEnumerable<Beast> beasts) => JsonSerializer.Serialize(beasts.Select(b => new
    {
        b.Id,
        b.Url,
        b.Width,
        b.Height,
        b.Facing,
        b.Nature.Name,
        b.Nature.Voice,
        b.PartsUrl,
        b.Rig.Gait,
        b.Rig.Body,
        b.Rig.Limbs,
        b.Rig.Features,
        Seed = Math.Abs(Beast.SeedOf(b.Id) % 100000),
    }), Json);

    /// <param name="scene">From <see cref="SceneOf"/>. Empty for a creature alone on its page, which walks back and forth by itself.</param>
    /// <param name="making">The drawing of this page that is becoming a creature, or null.</param>
    /// <param name="happening">What the creatures are doing with each other and saying, in words, for the page's description.</param>
    public static void Meadow(this UIView view, IReadOnlyList<Beast> beasts, string scene, string? chosen, DoodlebeastApp.Making? making, string happening, Func<string, Task> onTouch, string[]? style = null, string? key = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("doodle-meadow", new Dictionary<string, object?>
        {
            ["beasts"] = BeastsOf(beasts),
            ["scene"] = scene,
            ["chosen"] = chosen ?? "",
            ["making"] = making is { Problem: null } ? making.Words : "",
            ["cut"] = making is { Problem: null } ? making.Cut : "",
            ["world"] = JsonSerializer.Serialize(new { Hides = global::Meadow.Hides.Select(h => new[] { h.X, h.Y }), Sheet = new[] { global::Meadow.Sheet.X, global::Meadow.Sheet.Y }, global::Meadow.ArriveTime }, Json),
            ["content"] = beasts.Count == 0 ? "An empty paper meadow." : $"A paper meadow where {string.Join(", ", beasts.Select(b => b.Nature.Name))} walk about.{(happening.Length > 0 ? $" {happening}" : "")}",
            ["onTouchId"] = view.CreateAction<string>(args => onTouch(args.Value ?? "")),
        }, key: key, style: style, file: file, line: line);

    /// <summary>A sheet to draw on with felt-tip pens.</summary>
    /// <param name="starters">Addresses of drawings to start from.</param>
    /// <param name="onDone">Gets the drawing as a data address.</param>
    /// <param name="problem">Why the drawing that was sent last was not taken, which the sheet shows and after which it can be sent again.</param>
    /// <param name="keeps">The sheet shows the drawing that was sent last again, because it is no creature yet.</param>
    public static void Pad(this UIView view, IReadOnlyList<string> starters, Func<string, Task> onDone, string? problem, bool keeps, string[]? style = null, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("doodle-pad", new Dictionary<string, object?>
        {
            ["starters"] = JsonSerializer.Serialize(starters, Json),
            ["content"] = "A sheet of paper to draw a creature on.",
            ["problem"] = problem ?? "",
            ["keeps"] = keeps,
            ["onDoneId"] = view.CreateAction<string>(args => onDone(args.Value ?? "")),
        }, key: key, style: style, file: file, line: line);

    /// <summary>The camera of the device, with one button that takes the picture.</summary>
    /// <param name="onShot">Gets the picture as a data address.</param>
    /// <param name="onProblem">The camera can't be used.</param>
    /// <param name="problem">Why the picture that was taken last was not taken as a drawing, which the camera shows and after which another can be taken.</param>
    public static void Camera(this UIView view, Func<string, Task> onShot, Func<Task> onProblem, string? problem, string[]? style = null, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("doodle-camera", new Dictionary<string, object?>
        {
            ["content"] = "The camera. Hold the drawing up to it.",
            ["problem"] = problem ?? "",
            ["onShotId"] = view.CreateAction<string>(args => onShot(args.Value ?? "")),
            ["onProblemId"] = view.CreateAction<string>(_ => onProblem()),
        }, key: key, style: style, file: file, line: line);

    private static double Round(double value) => Math.Round(value, 4);
}
