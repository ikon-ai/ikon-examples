/// <summary>What the desk is given to draw.</summary>
/// <param name="Board">The cards of the five lanes as JSON (ClearDeskApp.View.cs, BoardJson).</param>
/// <param name="Thread">The open conversation with its facts and its draft as JSON, or empty.</param>
/// <param name="IsMine">The page shows the person's own mail and not the sample.</param>
/// <param name="HasMine">The person has mail of their own on a desk.</param>
/// <param name="Adding">How many files are arriving or being read.</param>
/// <param name="Notice">What was left out of the last upload, or why the model stopped reading, or empty.</param>
/// <param name="Summary">The desk in words, for a reader that can't see the page.</param>
public sealed record DeskProps(string Board, string Thread, bool IsMine, bool HasMine, bool IsMineUnread, int Adding, bool IsSorting, string Owner, string AsOf, string Notice, string Summary);

/// <summary>The desk, drawn in the browser by frontend-node/src/lib/cleardesk: five lanes, one open conversation, and its draft beside it.</summary>
public static class DeskNodes
{
    /// <param name="onOpen">A card was pressed: its id.</param>
    /// <param name="onDone">"id|1" or "id|0": the person is done with a conversation, or not after all.</param>
    /// <param name="onMove">"id|lane": the person puts a conversation in a lane; "id|" puts it back where it was sorted.</param>
    /// <param name="onPick">"id|index|pick|mark": the person picks "yes", "other" or "out" for a choice of the draft; the mark is that of the sentence they saw.</param>
    /// <param name="onLift">"id|1" or "id|0": the person says that a flagged conversation is fine, or flags it again.</param>
    /// <param name="onDesk">True for the person's own mail, false for the sample.</param>
    /// <param name="content">Four parts, in this order: the buttons of the top bar, what stands under a draft, what went wrong, and what stands under the lanes.</param>
    public static void ClearDesk(this UIView view, DeskProps desk, Func<string, Task> onOpen, Func<string, Task> onDone, Func<string, Task> onMove, Func<string, Task> onPick, Func<string, Task> onLift, Func<bool, Task> onDesk, Action<UIView> content)
    {
        view.AddNode(
            "cleardesk-desk",
            new Dictionary<string, object?>
            {
                ["board"] = desk.Board,
                ["thread"] = desk.Thread,
                ["mine"] = desk.IsMine,
                ["hasMine"] = desk.HasMine,
                ["mineUnread"] = desk.IsMineUnread,
                ["adding"] = desk.Adding,
                ["sorting"] = desk.IsSorting,
                ["owner"] = desk.Owner,
                ["asOf"] = desk.AsOf,
                ["notice"] = desk.Notice,
                ["openId"] = view.CreateAction<string>(args => onOpen(args.Value ?? "")),
                ["doneId"] = view.CreateAction<string>(args => onDone(args.Value ?? "")),
                ["moveId"] = view.CreateAction<string>(args => onMove(args.Value ?? "")),
                ["pickId"] = view.CreateAction<string>(args => onPick(args.Value ?? "")),
                ["liftId"] = view.CreateAction<string>(args => onLift(args.Value ?? "")),
                ["deskId"] = view.CreateAction<bool>(args => onDesk(args.Value)),
                ["content"] = desk.Summary,
            },
            content: content,
            key: "desk",
            style: ["h-dvh w-full"]);
    }
}
