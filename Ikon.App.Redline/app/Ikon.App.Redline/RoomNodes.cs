/// <summary>What the reading view is given to draw.</summary>
/// <param name="View">The comparison as JSON (Library/Sheet.cs): both versions for its owner, the changed words for a reader with a link.</param>
/// <param name="Notes">What was written about the changes, as JSON. Empty for a reader, whose view holds it.</param>
/// <param name="Picked">The number of the picked change, or 0.</param>
/// <param name="Me">The party that the reader says they are, or nothing.</param>
/// <param name="State">"comparing" while two versions are compared, "explaining" while a model writes, or nothing.</param>
/// <param name="Unexplained">How many changes have nothing written about them, because the model did not answer or was not asked.</param>
/// <param name="Asking">The question that is being answered, " " while one is being heard, or nothing.</param>
/// <param name="Answer">The answer to the last question about the picked change as JSON, or nothing.</param>
/// <param name="Missing">"gone", "failed" or "opening" when the page came for a comparison that it can't show, or nothing.</param>
/// <param name="Summary">The changes in words, for a reader that can't see the page.</param>
/// <param name="Showing">Which showing of a comparison this is. When it changes, the page takes the picked change from here.</param>
/// <param name="IsPreview">The owner is looking at what a link would show, before it is made.</param>
public sealed record RoomProps(string View, string Notes, int Picked, string Me, bool IsReader, bool IsSample, string State, int Unexplained, string Asking, string Answer, string Missing, string Summary, int Showing, bool IsPreview);

/// <summary>The reading view, drawn in the browser by frontend-node/src/lib/redline: the two versions side by side, the ribbon between them, and the changes beside them.</summary>
public static class RoomNodes
{
    /// <param name="content">Four parts, in this order: the buttons of the top bar, what can be done with the comparison, the question field, and what went wrong.</param>
    public static void RedlineRoom(this UIView view, RoomProps room, Func<int, Task> onPick, Func<string, Task> onMe, Action<UIView> content)
    {
        view.AddNode(
            "redline-room",
            new Dictionary<string, object?>
            {
                ["view"] = room.View,
                ["notes"] = room.Notes,
                ["picked"] = room.Picked,
                ["me"] = room.Me,
                ["reader"] = room.IsReader,
                ["sample"] = room.IsSample,
                ["state"] = room.State,
                ["unexplained"] = room.Unexplained,
                ["asking"] = room.Asking,
                ["answer"] = room.Answer,
                ["missing"] = room.Missing,
                ["showing"] = room.Showing,
                ["preview"] = room.IsPreview,
                ["pickId"] = view.CreateAction<int>(args => onPick(args.Value)),
                ["meId"] = view.CreateAction<string>(args => onMe(args.Value ?? "")),
                ["content"] = room.Summary,
            },
            content: content,
            key: "room",
            style: ["h-dvh w-full"]);
    }
}
