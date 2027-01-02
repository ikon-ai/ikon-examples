/// <summary>The hall with its ring, drawn in the browser by frontend-node/src/lib/cornerman.</summary>
public static class HallNodes
{
    /// <summary>What a page knows about a corner. A user's id is not for the others.</summary>
    public sealed record CornerData(string Kind, string Name, string Coach, bool IsPerson, IReadOnlyList<int> Plasters, int Medals);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="side">The corner this page looks from: 0 for blue, 1 for red.</param>
    /// <param name="coaches">The corners this page may shout for.</param>
    /// <param name="screen">"own" for a page with its own picture, "stage" for the big screen and "phone" for a phone in front of it.</param>
    /// <param name="onOpen">Called once, when the page can receive messages.</param>
    public static void Ring(this UIView view, IReadOnlyList<CornerData> corners, int side, IReadOnlyList<int> coaches, string screen, bool isMenuOpen, Func<Task> onOpen, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "cornerman-ring",
            new Dictionary<string, object?>
            {
                ["corners"] = JsonSerializer.Serialize(corners, Json),
                ["side"] = side,
                ["coaches"] = string.Join(' ', coaches),
                ["screen"] = screen,
                ["isMenuOpen"] = isMenuOpen,
                ["openId"] = view.CreateAction<string>(_ => onOpen(), unattended: true),
            },
            file: file,
            line: lineNumber);
}
