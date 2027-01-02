/// <summary>The table seen from above, drawn in the browser by frontend-node/src/lib/roundtable.</summary>
public static class TableNodes
{
    /// <summary>The cloth each adviser wears, by seat. The same colours are in branding/brand.md.</summary>
    public static readonly IReadOnlyList<string> Cloth = ["#8F9BD6", "#E8845C", "#93C48B", "#D38BC0", "#62C2C4"];

    /// <param name="stage">"idle", "reading", "debate" or "memo".</param>
    /// <param name="card">What lies in the middle of the table: the decision or its proposal. Empty on a table that waits, which then turns over the ready decisions.</param>
    /// <param name="speaker">The key of the adviser who has the floor, or nothing.</param>
    /// <param name="to">The key of the adviser who is answered, "you", or nothing.</param>
    /// <param name="stances">Where each adviser stands, by seat, from -2 to 2.</param>
    /// <param name="moveBeat">One more for every change of mind.</param>
    /// <param name="mover">The key of the adviser who changed their mind last.</param>
    /// <param name="hasStances">False on a table that has not sat yet, so no adviser shows a side.</param>
    public static void RoundTable(this UIView view, string stage, int number, string card, string speaker, string to, bool isSpeaking, bool isListening, IReadOnlyList<int> stances, bool hasStances, int moveBeat, string mover,
        [CallerFilePath] string file = "", [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "roundtable-table",
            new Dictionary<string, object?>
            {
                ["stage"] = stage,
                ["number"] = number,
                ["card"] = card,
                ["speaker"] = speaker,
                ["to"] = to,
                ["speaking"] = isSpeaking,
                ["listening"] = isListening,
                ["stances"] = string.Join(' ', stances.Select(Stance.Number)),
                ["hasStances"] = hasStances,
                ["moveBeat"] = moveBeat,
                ["mover"] = mover,
                ["seats"] = string.Join('\n', Table.All.Select(a => $"{a.Key}|{a.Name}|{a.Role}|{Cloth[(int)a.Seat]}")),
                ["samples"] = string.Join('\n', Samples.All.Select(s => s.Decision)),
                ["content"] = Describe(stage, speaker, to, isListening, stances, hasStances),
            },
            file: file,
            line: lineNumber);

    /// <summary>The picture in words, for whoever cannot see it.</summary>
    private static string Describe(string stage, string speaker, string to, bool isListening, IReadOnlyList<int> stances, bool hasStances)
    {
        var who = Table.OfKey(speaker) is { } adviser ? $"{adviser.Name} speaks{(Table.OfKey(to) is { } other ? $" to {other.Name}" : to == Table.You ? " to you" : "")}. " : isListening ? "The table listens to you. " : "";
        var where = hasStances ? string.Join(", ", Table.All.Select(a => $"{a.Name} {Stance.Label(stances[(int)a.Seat]).ToLowerInvariant()}")) : "Five advisers wait at a round table";
        return $"{stage}: {who}{where}";
    }
}
