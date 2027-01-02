/// <summary>What the reading room is given to draw.</summary>
/// <param name="Docs">The documents that a question is asked of, by id and name.</param>
/// <param name="Doc">The paragraphs of the open document as JSON, or nothing while it is being read.</param>
/// <param name="Answer">The answer as JSON (Library/Checker.cs), or nothing.</param>
/// <param name="Asking">The question that is being answered, or nothing.</param>
/// <param name="Adding">The name of a document that is being read, or nothing.</param>
/// <param name="Missing">"gone", "failed" or "opening" when the page came for an answer that it can't show, or nothing.</param>
/// <param name="Summary">The answer in words, for a reader that can't see the page.</param>
public sealed record RoomProps(IReadOnlyList<(string Id, string Name)> Docs, string DocId, string DocName, int DocPages, string Doc, string Answer, string Asking, bool IsReader, bool IsMine, bool HasMine, string Adding, string Missing, string Summary);

/// <summary>The reading room, drawn in the browser by frontend-node/src/lib/footnote: the document, the answer beside it, and the footnotes between them.</summary>
public static class RoomNodes
{
    /// <param name="content">Five parts, in this order: the buttons of the top bar, the buttons beside the document's name, what stands under an answer, the question field, and what went wrong.</param>
    public static void FootnoteRoom(this UIView view, RoomProps room, Func<string, Task> onOpen, Func<bool, Task> onShelf, Action<UIView> content)
    {
        view.AddNode(
            "footnote-room",
            new Dictionary<string, object?>
            {
                ["docs"] = JsonSerializer.Serialize(room.Docs.Select(d => new { id = d.Id, name = d.Name })),
                ["docId"] = room.DocId,
                ["docName"] = room.DocName,
                ["docPages"] = room.DocPages,
                ["doc"] = room.Doc,
                ["answer"] = room.Answer,
                ["asking"] = room.Asking,
                ["reader"] = room.IsReader,
                ["mine"] = room.IsMine,
                ["hasMine"] = room.HasMine,
                ["adding"] = room.Adding,
                ["missing"] = room.Missing,
                ["openId"] = view.CreateAction<string>(args => onOpen(args.Value ?? "")),
                ["shelfId"] = view.CreateAction<bool>(args => onShelf(args.Value)),
                ["content"] = room.Summary,
            },
            content: content,
            key: "room",
            style: ["h-dvh w-full"]);
    }
}
