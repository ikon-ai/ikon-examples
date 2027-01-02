using System.Runtime.CompilerServices;

/// <summary>
/// The city canvas. It mounts once and draws the <c>CitySnapshot</c> stream, so moving cars never go through the UI.
/// </summary>
public static class GridlockNodeExtensions
{
    public static void GridlockCity(
        this UIView view,
        bool interactive,
        string[]? style = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        view.AddNode(
            "gridlock-city",
            new Dictionary<string, object?>
            {
                ["interactive"] = interactive,
            },
            style: style,
            file: file,
            line: line);
    }
}
