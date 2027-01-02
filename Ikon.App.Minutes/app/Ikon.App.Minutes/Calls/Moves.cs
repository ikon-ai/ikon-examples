/// <summary>One thing that the AI wants to do on the table. It only asks: <see cref="Table"/> decides.</summary>
public sealed class Move
{
    [Description("decide, assign, ask, write, change, answer or drop")]
    public string Do { get; set; } = "";

    [Description("The id of the piece, for change, answer and drop. Otherwise empty")]
    public string Piece { get; set; } = "";

    [Description("The numbers of the lines it comes from. At least one of them is new")]
    public List<int> Lines { get; set; } = [];

    [Description("The most telling words of one of those lines, copied exactly and never translated, at most 12 words")]
    public string Quote { get; set; } = "";

    [Description("decide: the decision. assign: what is to be done, without who and when. ask: the question. answer: the answer. write: a name for the text or table, at most 5 words. change: the new words of a decision, task or question, or empty when they stay")]
    public string Text { get; set; } = "";

    [Description("assign, or change of a task: who does it, as the name of somebody in the call or a name that was said. Empty when nobody said who")]
    public string Who { get; set; } = "";

    [Description("assign, or change of a task: when, as it was said but in the language of the call. Empty when nobody said when")]
    public string When { get; set; } = "";

    [Description("write: text or table. Otherwise empty")]
    public string Form { get; set; } = "";

    [Description("write, or change of a text or table: what the writer has to do, in one sentence. Otherwise empty")]
    public string Brief { get; set; } = "";

    [Description("Each number, day, time or name that you write in another way than it was said, such as \"tomorrow\" for \"morgen\". Empty when everything stands as it was said")]
    public List<Fact> Facts { get; set; } = [];
}

/// <summary>Why a move was not made. It goes to the log, so it has none of the words that were said.</summary>
public enum Refusal
{
    NothingNew,
    NotSaid,
    NoSuchMove,
    NoSuchPiece,
    BeingEdited,
    NotAQuestion,
    AnswerNotSaid,
    ChangesNothing,
    NoWords,
    TableFull,
    AlreadyThere,
}

/// <summary>What became of a move.</summary>
/// <param name="Refusal">Null when it was done.</param>
/// <param name="PieceId">The piece that it was about.</param>
/// <param name="NeedsWriter">Whether a text or a table has to be written now.</param>
public sealed record Moved(Call Call, Refusal? Refusal, string PieceId = "", bool NeedsWriter = false);

/// <summary>Checks and makes the moves of the AI. Nothing comes to the table that nobody said.</summary>
public static class Table
{
    // How much of a quote has to be in the lines. A recognizer corrects a word now and then
    private const double QuoteShare = 0.8;

    // Often only a "yes" two lines later tells the AI that something was meant
    private const int LinesToCatchUp = 4;

    // Two pieces with this much in common are the same one
    private const double SameShare = 0.8;

    /// <param name="after">The last line that the AI had answered already. A move has to come from something newer, or from a line shortly before that nothing has come from.</param>
    /// <param name="held">The pieces that somebody is editing.</param>
    public static Moved Make(Call call, Move move, int after, IReadOnlySet<string> held, double at)
    {
        var lines = move.Lines.Distinct().Select(call.LineOf).OfType<Line>().Where(l => l.PersonId.Length > 0).OrderBy(l => l.Number).ToList();

        if (lines.Count == 0 || (lines[^1].Number <= after && !IsMissed(call, move, lines, after)))
        {
            return No(Refusal.NothingNew);
        }

        if (new Grounding.Ground(lines.Select(l => l.Text)).Share(move.Quote) < QuoteShare)
        {
            return No(Refusal.NotSaid);
        }

        var ground = GroundOf(call);
        var numbers = lines.Select(l => l.Number).ToImmutableList();
        var text = Check(move.Text).TrimEnd('.');

        switch (move.Do.Trim().ToLowerInvariant())
        {
            case "decide":
                return Add(new Piece("", Kind.Decision, text, Lines: numbers));

            case "assign":
                return Add(new Piece("", Kind.Task, text, WhoOf(move.Who), WhenOf(move.When), Lines: numbers));

            case "ask":
                return Add(new Piece("", Kind.Question, text, Lines: numbers));

            case "write":
                return Add(new Piece("", move.Form.Trim().ToLowerInvariant() == "table" ? Kind.Table : Kind.Text, text, Lines: numbers));

            case "change" or "answer" or "drop":
                break;

            default:
                return No(Refusal.NoSuchMove);
        }

        if (call.Find(move.Piece.Trim()) is not { } piece)
        {
            return No(Refusal.NoSuchPiece);
        }

        if (held.Contains(piece.Id))
        {
            return No(Refusal.BeingEdited);
        }

        var from = piece.Lines.Union(numbers).Order().ToImmutableList();

        switch (move.Do.Trim().ToLowerInvariant())
        {
            case "drop":
                return new Moved(Rules.Write(call, piece.Id, "", at, null), null, piece.Id);

            case "answer":
                return piece.Kind != Kind.Question ? No(Refusal.NotAQuestion)
                    : text.Length == 0 || Gaps.Pattern().IsMatch(text) ? No(Refusal.AnswerNotSaid)
                    : new Moved(Rules.Write(call, piece.Id, "", at, Rules.Trim(piece with { Body = text, Lines = from })), null, piece.Id);

            default:
                if (piece.IsSheet)
                {
                    // The writer makes the change, and the new lines are added to the piece with it
                    return new Moved(call, null, piece.Id, NeedsWriter: true);
                }

                // New words for a question that has its answer are a new answer
                var isAnswer = piece.Kind == Kind.Question && piece.Body.Length > 0 && text.Length > 0;
                var next = Rules.Trim(piece with
                {
                    Title = text.Length > 0 && !isAnswer ? text : piece.Title,
                    Body = isAnswer ? text : piece.Body,
                    Who = piece.Kind == Kind.Task && WhoOf(move.Who) is { Length: > 0 } who ? who : piece.Who,
                    When = piece.Kind == Kind.Task && WhenOf(move.When) is { Length: > 0 } when ? when : piece.When,
                    Lines = from,
                });
                return next.SaysTheSameAs(piece) ? No(Refusal.ChangesNothing) : new Moved(Rules.Write(call, piece.Id, "", at, next), null, piece.Id);
        }

        Moved No(Refusal why) => new(call, why);

        Moved Add(Piece added)
        {
            if (added.Title.Length == 0)
            {
                return No(Refusal.NoWords);
            }

            if (call.Pieces.Count >= Rules.MostPieces)
            {
                return No(Refusal.TableFull);
            }

            if (call.Pieces.Find(p => p.Kind == added.Kind && IsSame(p.Title, added.Title)) != null)
            {
                return No(Refusal.AlreadyThere);
            }

            // "We take the van for 80 a day" is what "We take the van" was, said in full
            if (added.Kind == Kind.Decision && call.Pieces.Find(p => p.Kind == Kind.Decision && !held.Contains(p.Id) && new Grounding.Ground([added.Title]).Share(p.Title) >= 1) is { } shorter)
            {
                return new Moved(Rules.Write(call, shorter.Id, "", at, Rules.Trim(shorter with { Title = added.Title, Lines = shorter.Lines.Union(added.Lines).Order().ToImmutableList() })), null, shorter.Id);
            }

            // Letters and numbers from one count, so that an id is never used again after an undo
            var id = $"p{call.LastNumber + 1}";
            return new Moved(Rules.Write(call, id, "", at, Rules.Trim(added with { Id = id })), null, id, added.IsSheet);
        }

        string Check(string words) => Grounding.Check(Amounts.WithNamedSigns(words, call.Currencies), ground, move.Facts, HasNames(call.Language));

        // A name or a day that nobody said is left out, and the task then shows that it is open
        string WhoOf(string who) =>
            call.People.Find(p => Grounding.Plain(p.Name) == Grounding.Plain(who))?.Name ?? (who.Trim().Length > 0 && ground.Share(who) >= 1 ? who.Trim() : "");

        string WhenOf(string when) =>
            when.Trim().Length > 0 && (ground.Share(when) >= 1 || move.Facts.Any(f => ground.Has(f.Said) && Grounding.Plain(f.Written).Length > 0 && Grounding.Plain(when).Contains(Grounding.Plain(f.Written), StringComparison.Ordinal))) ? when.Trim() : "";
    }

    /// <summary>A text or a table as the writer wrote it, with a gap for whatever nobody said.</summary>
    public static Piece Written(Call call, Piece piece, string body, IEnumerable<IEnumerable<string>> rows, IReadOnlyCollection<Fact> facts)
    {
        var ground = GroundOf(call);
        var checkedRows = rows.Select(r => r.Select(c => Check(c.Replace('\n', ' '))).ToImmutableList()).ToImmutableList();

        // Now and then a model writes the name of the table as a row of its own above the headings
        if (checkedRows.Count > 1 && checkedRows[0].Count < checkedRows[1].Count && checkedRows[0].Count(c => c.Length > 0) <= 1)
        {
            checkedRows = checkedRows.RemoveAt(0);
        }

        return Rules.Trim(piece with { Body = Check(body), Rows = checkedRows });

        string Check(string words) => Grounding.Check(Amounts.WithNamedSigns(words, call.Currencies), ground, facts, HasNames(call.Language));
    }

    /// <summary>What a piece may be made of: what was said, who is there, and what is on the table already, which was checked before.</summary>
    public static Grounding.Ground GroundOf(Call call) =>
        new([.. call.Lines.Where(l => l.PersonId.Length > 0).Select(l => l.Text), .. call.People.Select(p => p.Name), .. call.Pieces.SelectMany(p => p.Words)]);

    /// <summary>German writes every noun with a capital letter, so a capital letter says nothing there.</summary>
    public static bool HasNames(string language) => language != "de";

    private static bool IsSame(string a, string b) =>
        new Grounding.Ground([a]).Share(b) >= SameShare && new Grounding.Ground([b]).Share(a) >= SameShare;

    /// <summary>Whether the AI comes back for something new in lines that it passed over a moment ago.</summary>
    private static bool IsMissed(Call call, Move move, IReadOnlyList<Line> lines, int after) =>
        move.Do.Trim().ToLowerInvariant() is "decide" or "assign" or "write"
        && lines[0].Number > after - LinesToCatchUp
        && !call.Changes.Any(c => lines.Any(l => c.After?.Lines.Contains(l.Number) == true || c.Before?.Lines.Contains(l.Number) == true));
}
