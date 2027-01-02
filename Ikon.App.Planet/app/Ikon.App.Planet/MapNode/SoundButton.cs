using System.Runtime.CompilerServices;

namespace Planet.MapNode;

// iOS leaves playback silent after microphone capture starts. The SDK can rebuild the audio context, but
// only inside the press itself, and a view.Button handler runs on the server after that moment is gone.
public static class SoundButtonExtensions
{
    public const string NodeType = "planet-sound";

    public static void PlanetSoundButton(
        this IView view,
        string[]? style = null,
        string label = "Tap for sound",
        string restoredLabel = "Sound on",
        string utterance = "",
        string? key = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        view.AddNode(
            NodeType,
            new Dictionary<string, object?>
            {
                ["label"] = label,
                ["restoredLabel"] = restoredLabel,
                // Changes whenever the wall speaks again, which is what puts the button back to
                // offering itself rather than reporting the last press.
                ["utterance"] = utterance,
            },
            key: key,
            style: style,
            file: file,
            line: line);
    }
}
