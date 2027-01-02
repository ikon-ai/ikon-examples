/// <summary>A call between Anna and Ben, built line by line.</summary>
internal static class Talk
{
    public static Call Between(params string[] names) =>
        names.Aggregate(new Call("c", "en", DateTimeOffset.UnixEpoch), (call, name) => Rules.Enter(call, name.ToLowerInvariant(), name));

    public static Call Says(this Call call, string name, string text)
    {
        var at = call.Lines.Count * 5;
        return Rules.Say(call, name.ToLowerInvariant(), text, at, at + 3).Call;
    }

    /// <summary>Makes a move that comes from the last line and quotes it.</summary>
    public static Moved Then(this Call call, Move move, int after = 0, params string[] held)
    {
        move.Lines = move.Lines.Count > 0 ? move.Lines : [call.Lines[^1].Number];
        move.Quote = move.Quote.Length > 0 ? move.Quote : call.Lines[^1].Text;
        return Table.Make(call, move, after, held.ToHashSet(), 10);
    }
}
