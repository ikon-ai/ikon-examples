using System.Runtime.CompilerServices;

namespace Ikon.App.Demake;

/// <summary>
/// C# binding for the custom "demake-console" frontend component — the browser
/// half of the console (IRIS video out plus pad input). It renders the 60 Hz
/// DemakeFrame command stream locally; nothing per-tick flows through props.
/// </summary>
public static class DemakeConsoleExtensions
{
    public static void DemakeConsole(
        this UIView view,
        string[]? style = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        view.AddNode(
            "demake-console",
            new Dictionary<string, object?>(),
            key: "demake-console",
            style: style,
            file: file,
            line: line);
    }
}
