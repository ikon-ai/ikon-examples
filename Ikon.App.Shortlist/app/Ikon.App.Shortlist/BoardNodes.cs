/// <summary>What the board is given to draw.</summary>
/// <param name="Table">The requirements, the offers and the cells as JSON (Rules/Board.cs), or nothing.</param>
/// <param name="Ranking">Where each offer stands under the weights of this page, as JSON (Rules/Scoring.cs).</param>
/// <param name="Weights">The weights of this page, one for each requirement.</param>
/// <param name="View">"sample", "mine" or "link".</param>
/// <param name="Doc">The paragraphs of the open offer as JSON, or nothing.</param>
/// <param name="Reading">The ids of the offers that a model is reading now.</param>
/// <param name="Adding">The name of an offer that is being read from its file, or nothing.</param>
/// <param name="State">"gone", "failed" or "opening" for a link that can't be shown; "loading" or "unread" for a person's own comparison; or nothing.</param>
/// <param name="Summary">The table in words, for a reader that can't see the page.</param>
public sealed record BoardProps(string Table, string Ranking, IReadOnlyList<int> Weights, string View, bool HasMine, string DocId, string DocName, int DocPages, string Doc, IReadOnlyList<string> Reading, string Adding,
    string State, string Summary);

/// <summary>The board, drawn in the browser by frontend-node/src/lib/shortlist: the table, the scores, and the offer beside it with the quoted words lit.</summary>
public static class BoardNodes
{
    /// <param name="content">Five parts, in this order: the buttons of the top bar, the buttons beside the offer's name, what stands under the table, what an empty comparison offers, and what went wrong.</param>
    public static void ShortlistBoard(this UIView view, BoardProps board, Func<string, int, Task> onWeight, Func<string, Task> onOffer, Func<string, Task> onView, Func<string, string, int, int, Task> onPick,
        Action<UIView> content)
    {
        view.AddNode(
            "shortlist-board",
            new Dictionary<string, object?>
            {
                ["table"] = board.Table,
                ["ranking"] = board.Ranking,
                ["weights"] = JsonSerializer.Serialize(board.Weights),
                ["view"] = board.View,
                ["hasMine"] = board.HasMine,
                ["docId"] = board.DocId,
                ["docName"] = board.DocName,
                ["docPages"] = board.DocPages,
                ["doc"] = board.Doc,
                ["reading"] = JsonSerializer.Serialize(board.Reading),
                ["adding"] = board.Adding,
                ["state"] = board.State,

                // "<requirement id> <weight>", "<offer id>", "sample" or "mine", "<offer id> <requirement id> <line> <pick>"
                ["weightId"] = view.CreateAction<string>(args => Split(args.Value, 2) is [var requirement, var weight] && int.TryParse(weight, NumberStyles.None, CultureInfo.InvariantCulture, out var w) ? onWeight(requirement, w) : Task.CompletedTask),
                ["offerId"] = view.CreateAction<string>(args => onOffer(args.Value ?? "")),
                ["viewId"] = view.CreateAction<string>(args => onView(args.Value == "mine" ? "mine" : "sample")),
                ["pickId"] = view.CreateAction<string>(args =>
                    Split(args.Value, 4) is [var offer, var requirement, var line, var pick] && int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var l) && int.TryParse(pick, NumberStyles.None, CultureInfo.InvariantCulture, out var p) ? onPick(offer, requirement, l, p) : Task.CompletedTask),
                ["content"] = board.Summary,
            },
            content: content,
            key: "board",
            style: ["h-dvh w-full"]);
    }

    private static string[] Split(string? value, int parts) => value is { Length: > 0 and <= 120 } && value.Split(' ') is { } split && split.Length == parts ? split : [];
}
