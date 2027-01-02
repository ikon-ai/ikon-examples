/// <summary>The world itself, drawn in the browser by frontend-node/src/lib/sky.</summary>
public static class SkyNodes
{
    private sealed record PersonData(int Id, string Name, bool IsChild, Figure Figure);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string People = JsonSerializer.Serialize(Cast.All.Select(c => new PersonData(c.Id, c.Name, c.IsChild, c.Figure)), Json);

    /// <param name="land">The hills of Land, as JSON.</param>
    /// <param name="me">The colour of this window's god.</param>
    /// <param name="listener">Who hears what is said now.</param>
    /// <param name="chosen">Whose card is open, or 0.</param>
    /// <param name="isMenuOpen">A dialog is open, so the keys belong to it.</param>
    /// <param name="onChoose">Gets the id of a person who was tapped, or 0 for a tap beside everybody.</param>
    public static void Sky(this UIView view, string land, int me, int listener, int chosen, bool isMenuOpen, Func<string, Task> onChoose, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "sky-world",
            new Dictionary<string, object?>
            {
                ["land"] = land,
                ["people"] = People,
                ["me"] = me,
                ["listener"] = listener,
                ["chosen"] = chosen,
                ["isMenuOpen"] = isMenuOpen,
                ["chooseId"] = view.CreateAction<string>(args => onChoose(args.Value ?? "")),
            },
            file: file,
            line: lineNumber);

    public static string LandOf(World world) => JsonSerializer.Serialize(new { world.Seed, world.Land.Bumps }, Json);
}
