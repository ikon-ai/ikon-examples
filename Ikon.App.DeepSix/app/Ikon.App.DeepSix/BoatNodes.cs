/// <summary>The boat and its stations, drawn in the browser by frontend-node/src/lib/deepsix.</summary>
public static class BoatNodes
{
    /// <param name="holders">For each station: 0 when a computer hand has it, 1 when this page has it, 2 when another person has it.</param>
    /// <param name="screen">"stage" for a big screen that shows only the boat, and "play" for a page with stations.</param>
    /// <param name="isMenuOpen">A dialog is open, so keys are not for the boat.</param>
    /// <param name="onOpen">Called once, when the page can receive messages.</param>
    /// <param name="onLetGo">The person steps away from their stations.</param>
    public static void Boat(this UIView view, int number, string mission, string brief, IReadOnlyList<int> holders, string screen, bool isMenuOpen, Func<Task> onOpen, Func<Task> onLetGo, [CallerFilePath] string file = "",
        [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "deepsix-boat",
            new Dictionary<string, object?>
            {
                ["number"] = number,
                ["mission"] = mission,
                ["brief"] = brief,
                ["holders"] = string.Join(' ', holders),
                ["screen"] = screen,
                ["isMenuOpen"] = isMenuOpen,
                ["openId"] = view.CreateAction<string>(_ => onOpen(), unattended: true),
                ["letGoId"] = view.CreateAction<string>(_ => onLetGo()),
            },
            file: file,
            line: lineNumber);

    /// <summary>The depths of a dive as a line, with its moments marked.</summary>
    /// <param name="profile">The depth every five seconds.</param>
    /// <param name="marks">Seconds, depth and whether it was good, for each moment to mark.</param>
    public static void Profile(this UIView view, IReadOnlyList<double> profile, IReadOnlyList<double[]> marks, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "deepsix-profile",
            new Dictionary<string, object?> { ["profile"] = string.Join(' ', profile.Select(d => d.ToString(CultureInfo.InvariantCulture))), ["marks"] = JsonSerializer.Serialize(marks) },
            file: file,
            line: lineNumber);
}
