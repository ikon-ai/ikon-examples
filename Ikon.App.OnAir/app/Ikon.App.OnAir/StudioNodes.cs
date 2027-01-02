/// <summary>The parts of the page that the browser draws itself, in frontend-node/src/lib/onair.</summary>
public static class StudioNodes
{
    /// <summary>Each host's colour wherever their name appears. The same colours are in branding/brand.md and in palette.ts.</summary>
    public static string ColourOf(string who) => who switch
    {
        "nora" => "#FFB224",
        "felix" => "#3CCBDA",
        _ => "#ECEEF0",
    };

    /// <summary>The desk: the ON AIR light and a tape of each host's voice.</summary>
    /// <param name="speaker">"nora", "felix" or nothing.</param>
    /// <param name="isListening">Somebody who broke in has the floor.</param>
    /// <param name="hears">This page plays the sound, so its levels are real ones.</param>
    public static void Desk(this UIView view, bool isOnAir, string speaker, bool isSpeaking, bool isListening, bool hears, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "onair-desk",
            new Dictionary<string, object?>
            {
                ["onAir"] = isOnAir,
                ["speaker"] = speaker,
                ["speaking"] = isSpeaking,
                ["listening"] = isListening,
                ["hears"] = hears,
                ["content"] = !isOnAir ? "Off air" : isListening ? "On air. The hosts are listening to a question" : isSpeaking && speaker.Length > 0 ? $"On air. {Name(speaker)} is speaking" : "On air",
            },
            file: file,
            line: lineNumber);

    /// <summary>The document as a sheet of paper, with the passage that is being discussed lit.</summary>
    /// <param name="inSegment">The passages of the segment that is on.</param>
    public static void Paper(this UIView view, string title, string site, IReadOnlyList<Passage> passages, int lit, IReadOnlyList<int> inSegment, bool isCut, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "onair-script",
            new Dictionary<string, object?>
            {
                ["title"] = title,
                ["site"] = site,
                ["passages"] = string.Join('\n', passages.Select(p => p.Text.Replace('\n', ' '))),
                ["lit"] = lit,
                ["inSegment"] = string.Join(' ', inSegment.Select(n => n.ToString(CultureInfo.InvariantCulture))),
                ["cut"] = isCut,
            },
            file: file,
            line: lineNumber);

    /// <summary>
    /// A link to a studio, made by the page from its own address, so that a visitor stays on the site they came by. With <paramref name="opensByItself"/> the page also goes there at once,
    /// in place of the address it is at.
    /// </summary>
    /// <param name="room">The studio's id, or empty for the address without a room, which leads to the visitor's own studio.</param>
    public static void Door(this UIView view, string room, string label, bool opensByItself, [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "onair-door",
            new Dictionary<string, object?>
            {
                ["room"] = room,
                ["label"] = label,
                ["auto"] = opensByItself,
                ["content"] = label,
            },
            file: file,
            line: lineNumber);

    private static string Name(string key) => Hosts.All.FirstOrDefault(h => h.Key == key)?.Name ?? "A host";
}
