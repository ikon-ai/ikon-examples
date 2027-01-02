/// <summary>Where the telling of a comic is: 0 for the plan, 1 to 3 for the panels and 4 for the verdict.</summary>
/// <param name="Number">A new number plays the step.</param>
public sealed record Beat(string StoryId = "", int Step = 0, int Number = 0);

/// <summary>A sound outside the comics.</summary>
/// <param name="Voice">The address of something the narrator says after the sound.</param>
/// <param name="Number">A new number plays it.</param>
public sealed record Cue(Sound Sound = Sound.Pop, string Voice = "", int Number = 0);

/// <summary>The comics and their sounds, drawn in the browser by frontend-node/src/lib/comic.</summary>
public static class ComicNodes
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="beat">Follows the show. Null for a finished comic that a person can play again.</param>
    /// <param name="scene">The address of the situation's picture, for the page on which the plan is said.</param>
    public static void Comic(this UIView view, Story story, Beat? beat, bool hasSound, string scene = "", string[]? style = null, string? key = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "comic",
            new Dictionary<string, object?>
            {
                ["story"] = ToScreen(story),
                ["step"] = beat?.Step ?? -1,
                ["beat"] = beat?.Number ?? 0,
                ["sound"] = hasSound,
                ["scene"] = scene,
                ["content"] = InWords(story, beat?.Step ?? Rules.PanelsInStory + 1),
            },
            key: key,
            style: style,
            file: file,
            line: lineNumber);

    public static void ComicCue(this UIView view, Cue cue, bool hasSound, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "comic-cue",
            new Dictionary<string, object?> { ["cue"] = cue.Sound.ToString(), ["voice"] = cue.Voice, ["beat"] = cue.Number, ["sound"] = hasSound },
            file: file,
            line: lineNumber);

    public static string LabelOf(Outcome outcome) => outcome switch
    {
        Outcome.Works => "It works",
        Outcome.Half => "Half works",
        _ => "Backfires",
    };

    /// <summary>A comic that was skipped before it was written has no verdict yet, and the points of a lost comic.</summary>
    private static string LabelOf(Story story) => story.IsWritten ? LabelOf(story.Outcome) : "Still being written";

    /// <summary>What a screen reader gets: as much as has been told.</summary>
    private static string InWords(Story story, int step)
    {
        var told = string.Join(" ", story.Panels.Take(step).Select(p => p.Caption.Text));
        var verdict = step > Rules.PanelsInStory ? $"{LabelOf(story)}: {story.Reason.Text}".TrimEnd(' ', ':') : "";
        return $"{story.Name}: «{story.Plan.Text}» {told} {verdict}".TrimEnd();
    }

    private static string ToScreen(Story story) => JsonSerializer.Serialize(new
    {
        story.Id,
        story.Name,
        Hero = story.Hero.Url,
        story.Plan,
        story.Title,
        Outcome = (story.IsWritten ? story.Outcome : Outcome.Half).ToString(),
        Label = LabelOf(story),
        story.Quote,
        story.Reason,
        story.Points,
        Panels = story.Panels.Select(p => new { p.Caption, p.Noise, Sound = p.Sound.ToString(), p.Picture, p.IsDrawn }),
    }, Json);
}
