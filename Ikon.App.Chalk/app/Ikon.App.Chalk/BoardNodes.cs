/// <summary>The pavement and the drawings on it, drawn in the browser by frontend-node/src/lib/chalk.</summary>
public static class BoardNodes
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The ground that everything is drawn on.</summary>
    public static void Pavement(this UIView view, string[] style, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("chalk-pavement", new Dictionary<string, object?>(), style: style, file: file, line: line);

    /// <param name="number">Tells this drawing from the ones before it.</param>
    /// <param name="shown">The parts that are there already.</param>
    /// <param name="asked">What is written on the board while the teacher thinks, or empty.</param>
    /// <param name="goal">What the learner has to do now, or empty.</param>
    /// <param name="cheers">Counts the goals that were reached.</param>
    /// <param name="note">A small remark at the bottom, or empty.</param>
    /// <param name="isThinking">Goes on scribbling until the teacher has something to say.</param>
    /// <param name="isPreview">Draws it all at once, without words, and nobody can touch it.</param>
    public static void Board(this UIView view, string[] style, Scene? scene, int number, IEnumerable<string> shown, string asked = "", string goal = "", int cheers = 0, string note = "", bool isThinking = false, bool isPreview = false,
        string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var props = new Dictionary<string, object?>
        {
            ["scene"] = scene == null ? "" : JsonSerializer.Serialize(Wire(scene), Json),
            ["number"] = number,
            ["shown"] = string.Join(",", shown),
            ["asked"] = asked,
            ["goal"] = goal,
            ["cheers"] = cheers,
            ["note"] = note,
            ["isThinking"] = isThinking,
            ["isPreview"] = isPreview,
            ["content"] = isPreview ? null : scene == null ? asked : $"{scene.Title}. A drawing of {string.Join(", ", scene.Parts)}. {goal}",
        };

        view.AddNode("chalk-board", props, key: key, style: style, file: file, line: line);
    }

    private static object Wire(Scene scene) => new
    {
        scene.Block,
        scene.Title,
        scene.Parts,
        scene.Options,
        scene.Events,
        Knobs = scene.Knobs.Select(k => new { k.Name, k.Label, k.Min, k.Max, k.Step, k.Value, k.Unit, IsFixed = scene.Fixed.Contains(k.Name) }),
        Outputs = scene.Outputs.Select(o => new { Name = o.Key, Tokens = o.Value.Tokens }),
        Curves = scene.Options.Where(o => o.Key is "y" or "y2").ToDictionary(o => o.Key, o => Formula.Parse(o.Value).Tokens),
        Items = scene.Items.Select(i => new { i.Kind, i.Name, i.Text, i.Color, i.IsFilled, i.IsDashed, Numbers = i.Numbers.ToDictionary(n => n.Key, n => n.Value.Tokens) }),
    };
}
