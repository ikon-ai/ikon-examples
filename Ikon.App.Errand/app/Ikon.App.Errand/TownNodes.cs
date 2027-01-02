/// <summary>The town with its runners, drawn in the browser by frontend-node/src/lib/town. It gets what happened step by step and moves by itself.</summary>
public static class TownNodes
{
    // A part that is full never changes again, so a new step sends only the last part
    private const int StepsInPart = 20;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <param name="again">Counts up to show a finished errand from its beginning.</param>
    /// <param name="focus">The page to look at closely, or 0.</param>
    /// <param name="onPage">Somebody pressed the house of a page.</param>
    public static void Town(this UIView view, Errand? errand, string[] runners, int again, int focus, bool isQuiet, Func<int, Task> onPage, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var picks = errand == null ? [] : Judge.Pick(errand);
        var props = new Dictionary<string, object?>
        {
            ["cast"] = JsonSerializer.Serialize(new
            {
                Id = errand == null ? "" : $"{errand.Id}/{errand.SentAt.ToUnixTimeSeconds()}",
                Stage = errand?.Stage ?? Stage.Asking,
                Runners = runners.Take(errand?.Brief?.Trails.Count ?? 3),
                // A house has its shape from its site, but its name only once the name has been checked
                Pages = (errand?.Pages ?? []).Select(p => new { p.Id, Host = Links.NameOf(p), Shape = ShapeOf(p), p.Title, p.Runner }),
                Picks = picks.Where(p => p.Facts.Count > 0).Select(p => new { p.Name, Page = HouseOf(errand!, p) }),
            }, Json),
            ["again"] = again,
            ["focus"] = focus,
            ["quiet"] = isQuiet,
            ["content"] = InWords(errand, picks),
            ["onPageId"] = view.CreateAction<int>(args => onPage(args.Value)),
        };
        var parts = (errand?.Steps ?? []).Chunk(StepsInPart).ToList();
        props["parts"] = parts.Count;

        for (var i = 0; i < parts.Count; i++)
        {
            props[$"steps{i}"] = JsonSerializer.Serialize(parts[i].Select(s => new object[] { s.At, s.Kind, s.Runner, s.Page, PageText.Clip(s.Text, 74) }), Json);
        }

        view.AddNode("errand-town", props, file: file, line: line);
    }

    // The same house when the errand is played again, and nothing that tells the name of the site
    private static string ShapeOf(Page page) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Address.HostOf(page.Asked.Length > 0 ? page.Asked : page.Url))))[..8];

    /// <summary>The house that a choice stands for: the page that says most about it. Two choices from one page stand at the same house.</summary>
    public static int HouseOf(Errand errand, Option option) =>
        option.Facts.GroupBy(f => f.Page).OrderByDescending(g => errand.PageOf(g.Key) is { } p && Address.Clean(option.Link) is { } link && p.Is(link)).ThenByDescending(g => g.Count()).First().Key;

    /// <summary>What a screen reader gets.</summary>
    private static string InWords(Errand? errand, ImmutableList<Option> picks)
    {
        if (errand?.Brief is not { } brief)
        {
            return "A town map with hares who wait for an errand";
        }

        var read = errand.Pages.Count(p => p.State == PageState.Read);
        var thrown = errand.Pages.Count(p => p.State is PageState.Thrown or PageState.Closed);
        return $"A town map where {brief.Trails.Count} hares run the errand {brief.Title}. {read} pages helped, {thrown} didn't. {(picks.Count > 0 ? $"Best so far: {string.Join(", ", picks.Select(p => p.Name))}" : "")}";
    }
}
