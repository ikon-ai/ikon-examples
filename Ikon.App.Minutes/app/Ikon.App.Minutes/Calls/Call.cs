/// <summary>What a piece on the table is.</summary>
public enum Kind
{
    Decision,
    Task,
    Question,
    Text,
    Table,
}

/// <param name="Id">A hash of the user id, because the page of the call is opened by a link.</param>
/// <param name="Color">The place in the list of colours.</param>
public sealed record Person(string Id, string Name, int Color);

/// <summary>Something that somebody said.</summary>
/// <param name="From">Seconds from the start of the call.</param>
/// <param name="Doubts">The numbers in it that can be read in two ways, until somebody says which it is.</param>
public sealed record Line(int Number, string PersonId, string Name, string Text, double From, double To, ImmutableList<Doubt>? Doubts = null)
{
    public ImmutableList<Doubt> Doubts { get; init; } = Doubts ?? [];
}

/// <summary>One thing on the table. What nobody has said yet stands in square brackets as a short question, such as "[Which day?]".</summary>
/// <param name="Title">The decision, the task or the question itself, or the name of a text or a table.</param>
/// <param name="Who">Who does a task.</param>
/// <param name="When">When it is done, in the words that were said.</param>
/// <param name="Body">The words of a text, or the answer to a question.</param>
/// <param name="Rows">The rows of a table. The first one has the headings.</param>
/// <param name="Lines">The numbers of the lines it came from.</param>
/// <param name="Agreed">The people who agreed to it as it is now.</param>
public sealed record Piece(
    string Id,
    Kind Kind,
    string Title,
    string Who = "",
    string When = "",
    string Body = "",
    ImmutableList<ImmutableList<string>>? Rows = null,
    ImmutableList<int>? Lines = null,
    ImmutableList<string>? Agreed = null)
{
    public ImmutableList<ImmutableList<string>> Rows { get; init; } = Rows ?? [];

    public ImmutableList<int> Lines { get; init; } = Lines ?? [];

    public ImmutableList<string> Agreed { get; init; } = Agreed ?? [];

    public bool IsSheet => Kind is Kind.Text or Kind.Table;

    public bool IsEmpty => Kind == Kind.Text ? Body.Length == 0 : Kind == Kind.Table && Rows.Count == 0;

    /// <summary>The place of <see cref="When"/> in <see cref="Words"/>.</summary>
    public const int WhenField = 2;

    /// <summary>The place of <see cref="Body"/> in <see cref="Words"/>. The cells of the table come after it.</summary>
    public const int BodyField = 3;

    /// <summary>All the words of the piece.</summary>
    public IEnumerable<string> Words => [Title, Who, When, Body, .. Rows.SelectMany(r => r)];

    /// <summary>The piece with each of its <see cref="Words"/> changed, in the same order.</summary>
    /// <param name="change">Gets the words and their place.</param>
    public Piece With(Func<string, int, string> change)
    {
        var field = 0;
        return this with
        {
            Title = change(Title, field++),
            Who = change(Who, field++),
            When = change(When, field++),
            Body = change(Body, field++),
            Rows = [.. Rows.Select(r => r.Select(c => change(c, field++)).ToImmutableList())],
        };
    }

    /// <summary>Whether the two pieces have the same words, so that somebody who agreed to one has agreed to the other too.</summary>
    public bool SaysTheSameAs(Piece other) => Words.SequenceEqual(other.Words);
}

/// <summary>One change to one piece. Undo puts <paramref name="Before"/> back.</summary>
/// <param name="By">The person who made it, or empty for the AI.</param>
/// <param name="Before">Null when the change put the piece on the table.</param>
/// <param name="After">Null when the change took it away.</param>
public sealed record Change(int Number, string PieceId, string By, double At, Piece? Before, Piece? After);

/// <summary>A call and the page it leaves behind.</summary>
/// <param name="Language">The language of the pieces, as a code such as "en".</param>
/// <param name="Seconds">How long people have been in the call.</param>
/// <param name="IsForgotten">Whether somebody deleted what was said.</param>
/// <param name="Currencies">The signs of the currencies that somebody has named.</param>
/// <param name="HasLeftOut">Whether the AI wrote something that its check refused.</param>
public sealed record Call(
    string Id,
    string Language,
    DateTimeOffset StartedAt,
    double Seconds = 0,
    ImmutableList<Person>? People = null,
    ImmutableList<Line>? Lines = null,
    ImmutableList<Piece>? Pieces = null,
    ImmutableList<Change>? Changes = null,
    int LastNumber = 0,
    bool IsForgotten = false,
    string Currencies = "",
    bool HasLeftOut = false)
{
    public ImmutableList<Person> People { get; init; } = People ?? [];

    public ImmutableList<Line> Lines { get; init; } = Lines ?? [];

    public ImmutableList<Piece> Pieces { get; init; } = Pieces ?? [];

    public ImmutableList<Change> Changes { get; init; } = Changes ?? [];

    public bool HasBeenHeld => People.Count > 0;

    public Piece? Find(string pieceId) => Pieces.Find(p => p.Id == pieceId);

    public Person? PersonOf(string personId) => People.Find(p => p.Id == personId);

    public Line? LineOf(int number) => Lines.Find(l => l.Number == number);

    /// <summary>What a piece was before each change to it, the newest first.</summary>
    public IEnumerable<Change> HistoryOf(string pieceId) => Changes.Where(c => c.PieceId == pieceId).Reverse();
}
