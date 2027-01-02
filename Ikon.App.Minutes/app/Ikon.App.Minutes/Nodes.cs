/// <summary>What the browser draws itself, in frontend-node/src/lib/minutes.</summary>
public static class Nodes
{
    /// <summary>One of the drawn colleagues of the example.</summary>
    public static void Colleague(this UIView view, string look, string name, bool isTalking, string[] style, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("minutes-colleague", new Dictionary<string, object?> { ["look"] = look, ["isTalking"] = isTalking, ["content"] = isTalking ? $"{name}, talking" : name }, key: look, style: style, file: file, line: line);

    /// <summary>The words of a text, letter by letter while they grow, with its gaps and its amounts to press.</summary>
    /// <param name="firstGap">How many gaps the piece has before this text.</param>
    /// <param name="onGap">Called with the number of a gap in the piece. Null when they can't be pressed.</param>
    /// <param name="marks">The marks of the whole piece. Those of <paramref name="field"/> are drawn.</param>
    /// <param name="onMark">Called with the place of a mark in <paramref name="marks"/>.</param>
    /// <param name="isVeiled">Whether the text is only the shape of one.</param>
    /// <param name="level">The level when the text is a heading.</param>
    public static void Words(this UIView view, string text, bool isGrowing, string[] style, int firstGap = 0, Func<int, Task>? onGap = null, IReadOnlyList<Mark>? marks = null, int field = 0, Func<int, Task>? onMark = null, bool isVeiled = false, int level = 0, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("minutes-words", new Dictionary<string, object?>
        {
            ["text"] = text,
            ["isGrowing"] = isGrowing,
            ["isVeiled"] = isVeiled,
            ["level"] = level,
            ["firstGap"] = firstGap,
            ["marks"] = isGrowing ? null : ForPage(marks, m => m.Field == field, _ => [0, 0]),
            ["onGapId"] = onGap == null ? null : view.CreateAction<int>(args => onGap(args.Value)),
            ["onMarkId"] = onMark == null ? null : view.CreateAction<int>(args => onMark(args.Value)),
            ["content"] = isVeiled ? "" : text,
        }, key: key, style: style, file: file, line: line);

    /// <summary>A table with its gaps and its amounts to press. New rows slide in.</summary>
    public static void Rows(this UIView view, IReadOnlyList<IReadOnlyList<string>> rows, bool isGrowing, string[] style, int firstGap = 0, Func<int, Task>? onGap = null, IReadOnlyList<Mark>? marks = null, Func<int, Task>? onMark = null, bool isVeiled = false, string? key = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var width = rows.Count == 0 ? 1 : Math.Max(1, rows[0].Count);
        view.AddNode("minutes-rows", new Dictionary<string, object?>
        {
            ["rows"] = rows,
            ["isGrowing"] = isGrowing,
            ["isVeiled"] = isVeiled,
            ["firstGap"] = firstGap,
            ["marks"] = isGrowing ? null : ForPage(marks, m => m.Field > Piece.BodyField, m => [(m.Field - Piece.BodyField - 1) / width, (m.Field - Piece.BodyField - 1) % width]),
            ["onGapId"] = onGap == null ? null : view.CreateAction<int>(args => onGap(args.Value)),
            ["onMarkId"] = onMark == null ? null : view.CreateAction<int>(args => onMark(args.Value)),
            ["content"] = isVeiled ? "" : string.Join("\n", rows.Select(r => string.Join(" | ", r))),
        }, key: key, style: style, file: file, line: line);
    }

    /// <summary>Each mark as six numbers: its place in the list, its row and column, where it starts and ends, and 1 when it has to be checked.</summary>
    private static int[][] ForPage(IReadOnlyList<Mark>? marks, Func<Mark, bool> isHere, Func<Mark, int[]> cellOf) =>
        [.. (marks ?? []).Index().Where(m => isHere(m.Item)).Select(m => (int[])[m.Index, .. cellOf(m.Item), m.Item.Start, m.Item.Start + m.Item.Length, m.Item.Doubt == null ? 0 : 1])];

    /// <summary>Shows what the others point at, and tells them what this person points at. A piece is found by its <c>data-piece</c>.</summary>
    /// <param name="latest">What the AI changed last, which is scrolled into view while the person does nothing.</param>
    public static void Pointers(this UIView view, bool canPoint, Change? latest, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        view.AddNode("minutes-pointers", new Dictionary<string, object?> { ["canPoint"] = canPoint, ["latest"] = latest == null ? null : $"{latest.Number} {latest.PieceId}" }, file: file, line: line);
}
