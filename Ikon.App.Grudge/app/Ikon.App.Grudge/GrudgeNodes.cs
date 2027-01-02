/// <summary>The arena, drawn in the browser by frontend-node/src/lib/grudge.</summary>
public static class GrudgeNodes
{
    // Names only: a user's id is not for the others
    private sealed record PersonData(int Seat, int Client, string Name);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <param name="me">The client session of this page, or 0 for a page that only watches a card.</param>
    /// <param name="isCard">The page shows him beaten, as on a card, and not the fight.</param>
    /// <param name="line">What the boss is saying, so that his mouth moves.</param>
    /// <param name="isMenuOpen">A dialog is open, so the keys belong to it.</param>
    /// <param name="onOpen">Called once, when the page can receive messages.</param>
    public static void GrudgeArena(this UIView view, int form, Plan plan, IEnumerable<Arena.Person> people, int me, bool isCard, string line, bool isMenuOpen, bool isMuted, Func<Task> onOpen, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "grudge-arena",
            new Dictionary<string, object?>
            {
                ["form"] = form,
                ["title"] = plan.Title,
                ["look"] = JsonSerializer.Serialize(plan.Look, Json),
                ["people"] = JsonSerializer.Serialize(people.Select(p => new PersonData(p.Seat, p.Client, p.Name)), Json),
                ["me"] = me,
                ["isCard"] = isCard,
                ["line"] = line,
                ["isMenuOpen"] = isMenuOpen,
                ["isMuted"] = isMuted,
                ["openId"] = view.CreateAction<string>(_ => onOpen(), unattended: true),
            },
            file: file,
            line: lineNumber);
}
