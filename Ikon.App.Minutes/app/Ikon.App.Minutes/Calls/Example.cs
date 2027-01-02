/// <summary>
/// The call between three made-up colleagues that a visitor sees first. What they say and what the AI answers is written in
/// <c>private/example/call.json</c>. It goes through the same rules as a real call.
/// </summary>
public sealed record Example(IReadOnlyList<Example.Colleague> People, IReadOnlyList<Example.Step> Steps)
{
    /// <param name="Look">Which drawing it is, in <c>frontend-node/src/lib/minutes/colleague.tsx</c>.</param>
    public sealed record Colleague(string Name, string Look);

    /// <summary>One line, and what comes of it.</summary>
    /// <param name="Who">The colleague, or empty for the AI, which answers aloud.</param>
    /// <param name="Seconds">How long the voice takes. <c>scripts/example-voices.py</c> writes it.</param>
    /// <param name="Agree">The pieces that this colleague agrees to while speaking.</param>
    public sealed record Step(string Who, string Say, double Seconds, IReadOnlyList<Work>? Work = null, IReadOnlyList<string>? Agree = null);

    /// <summary>A move, and the whole text or table when it writes one.</summary>
    /// <param name="Name">What the later steps call the piece.</param>
    /// <param name="Move">Its lines are filled in when the step is played.</param>
    public sealed record Work(string Name, Move Move, string Body = "", IReadOnlyList<IReadOnlyList<string>>? Rows = null);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Example Read(string json) => JsonSerializer.Deserialize<Example>(json, Json)!;

    /// <summary>The empty call that the example begins with.</summary>
    public Call Start() => People.Aggregate(new Call("example", "en", DateTimeOffset.UnixEpoch), (call, p) => Rules.Enter(call, p.Look, p.Name));

    public string PersonId(string name) => People.First(p => p.Name == name).Look;

    /// <summary>Makes one move of the example.</summary>
    /// <param name="names">Which piece each name stands for.</param>
    public static Moved Make(Call call, Work work, Line line, IDictionary<string, string> names, double at)
    {
        var move = work.Move;
        var moved = Table.Make(call, new Move
        {
            Do = move.Do,
            Piece = names.TryGetValue(work.Name, out var id) ? id : "",
            Lines = [line.Number],
            Quote = move.Quote.Length > 0 ? move.Quote : line.Text,
            Text = move.Text,
            Who = move.Who,
            When = move.When,
            Form = move.Form,
            Brief = move.Brief,
            Facts = move.Facts,
        }, line.Number - 1, new HashSet<string>(), at);
        names[work.Name] = moved.PieceId;
        return moved;
    }

    /// <summary>Puts a text or a table on the table, after it has grown there.</summary>
    public static Call Finish(Call call, Work work, Line line, string pieceId, double at) =>
        call.Find(pieceId) is { } piece
            ? Rules.Write(call, pieceId, "", at, Table.Written(call, piece with { Lines = piece.Lines.Union([line.Number]).Order().ToImmutableList() }, work.Body, work.Rows ?? [], []))
            : call;
}
