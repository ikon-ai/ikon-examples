/// <summary>Why a sentence of a model is not shown.</summary>
public enum Why
{
    /// <summary>Its quote is not in the documents word for word.</summary>
    Quote,

    /// <summary>Its quote is too short to prove anything, or as long as a page.</summary>
    Length,

    /// <summary>It has a number that its quote does not have, or has it with another unit, or a date whose day or year is another.</summary>
    Number,

    /// <summary>It names a month or a weekday that its quote does not name.</summary>
    Date,

    /// <summary>It has a name that is not in the passage of its quote, the question or the document's name.</summary>
    Name,

    /// <summary>It is too short or too long, or holds a link or markup.</summary>
    Shape,

    /// <summary>The answer already has as many sentences as an answer may have.</summary>
    TooMany,
}

/// <summary>One sentence as a model hands it in.</summary>
/// <param name="Passage">The number of the passage it says the quote is from, or 0.</param>
public sealed record Claim(string Text, string Quote, int Passage);

/// <summary>Reads what a model writes: for each sentence a line "S:", a line "P:" and a line "Q:", or the one word NONE.</summary>
public static partial class Draft
{
    public const string Nothing = "NONE";

    [GeneratedRegex(@"^\s*[-*]*\s*\**\s*([SPQ])\d*\s*\**\s*:\s*\**\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Line { get; }

    /// <param name="isEnded">False while the model still writes. The last line is then not read, because it may not be whole.</param>
    /// <returns>The sentences that are whole so far, in order.</returns>
    public static IReadOnlyList<Claim> Read(string text, bool isEnded)
    {
        var lines = text.Replace("\r", "").Split('\n').ToList();

        if (!isEnded && lines.Count > 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        var claims = new List<Claim>();
        string? sentence = null;
        var passage = 0;

        foreach (var line in lines)
        {
            if (Line.Match(line) is not { Success: true } match)
            {
                // A model now and then leaves out the "S:". The line above "P:" is the sentence then
                if (line.Trim().Length > 0)
                {
                    (sentence, passage) = (line.Trim(), 0);
                }

                continue;
            }

            var value = match.Groups[2].Value.Trim().TrimEnd('*').Trim();

            switch (char.ToUpperInvariant(match.Groups[1].Value[0]))
            {
                case 'S':
                    (sentence, passage) = (value, 0);
                    break;
                case 'P':
                    passage = int.TryParse(new string([.. value.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit)]), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
                    break;
                case 'Q' when sentence != null:
                    claims.Add(new Claim(sentence, value, passage));
                    sentence = null;
                    break;
            }
        }

        return claims;
    }

    /// <summary>Whether the model said that the passages do not answer the question: the one word, and nothing else.</summary>
    public static bool SaysNothing(string text) => Read(text, isEnded: true).Count == 0 && text.Trim().Trim('.', '*', '"', '\'', ' ', '\n').Equals(Nothing, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a finished reply can be read at all: it has a sentence with a quote, or it says NONE. Prose, a refusal, an empty reply or one that was cut off before its first quote is no answer,
    /// and the page must not tell the person that the documents are silent.</summary>
    public static bool IsReadable(string text) => Read(text, isEnded: true).Count > 0 || SaysNothing(text);
}

/// <summary>A sentence of an answer, with the number of its footnote.</summary>
public sealed record Sentence(string Text, int Note);

/// <summary>A footnote: the quoted words and where they stand. It holds nothing else of the document.</summary>
/// <param name="Doc">The id of the document.</param>
/// <param name="HasPages">False for a document of one page, such as pasted text without form feeds. Its footnotes name the paragraph.</param>
/// <param name="Paragraph">The number of the paragraph, from 1. Headings are counted too.</param>
public sealed record Note(int Number, string Doc, string DocName, int Page, bool HasPages, int Paragraph, string Quote, IReadOnlyList<Span> Spans);

public sealed record Refusal(Why Why, int Count);

/// <summary>An answer as the page shows it and as the database keeps it. It holds the quoted words and never a document.</summary>
/// <param name="IsDone">False while the model still writes.</param>
/// <param name="IsUnread">No passage shares a word with the question, so no model was asked. The page then says that nothing was found, not that the documents are silent.</param>
public sealed record Answer(string Question, IReadOnlyList<Sentence> Sentences, IReadOnlyList<Note> Notes, IReadOnlyList<Refusal> Refused, bool IsDone = true, bool IsUnread = false)
{
    public static Answer Empty(string question, bool isDone = true, bool isUnread = false) => new(question, [], [], [], isDone, isUnread);

    public int RefusedCount => Refused.Sum(r => r.Count);

    /// <summary>The words that somebody with the link sees whatever the names of the documents are: the question, the sentences and the quoted words.</summary>
    public IEnumerable<string> Words() => Sentences.Select(s => s.Text).Prepend(Question).Concat(Notes.Select(n => n.Quote));

    /// <summary>The names of the documents that the answer quotes. A reader sees them only when they passed a check of their own.</summary>
    public IEnumerable<string> Names() => Notes.Select(n => n.DocName).Distinct(StringComparer.Ordinal);

    /// <summary>The answer as somebody else reads it by a link: the question, the sentences, the quoted words and the page or paragraph of each. It has no id of a document and no place in its text.</summary>
    /// <param name="isNamed">Whether the names of the documents passed their check. Otherwise they are left out.</param>
    public Answer ForReader(bool isNamed) => this with { Notes = [.. Notes.Select(n => n with { Doc = "", DocName = isNamed ? n.DocName : "", Spans = [] })] };
}

/// <summary>Decides, sentence by sentence, what of a model's answer is shown. A sentence is shown only with a quote that stands in a document word for word and has its numbers and dates, and with names that are in the passage of the quote, the question or the document's name.</summary>
public sealed class Checker(string question, IReadOnlyList<Passage> passages, IReadOnlyList<Indexed> shelf)
{
    public const int MostSentences = 6;
    public const int LongestSentence = 320;
    private readonly List<Sentence> _sentences = [];
    private readonly List<Note> _notes = [];
    private readonly Dictionary<Why, int> _refused = [];
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);

    public Answer Answer(bool isDone) => new(question, [.. _sentences], [.. _notes], [.. _refused.OrderBy(r => r.Key).Select(r => new Refusal(r.Key, r.Value))], isDone);

    /// <returns>Why the sentence is not shown, or null when it is.</returns>
    public Why? Take(Claim claim)
    {
        var why = Try(claim);

        if (why is { } reason)
        {
            _refused[reason] = _refused.GetValueOrDefault(reason) + 1;
        }

        return why;
    }

    private Why? Try(Claim claim)
    {
        var text = claim.Text.Trim();

        // The same sentence twice is shown once, and is no refusal. One that was refused may come again with a better quote
        if (_said.Contains(Plain.Of(text).Text))
        {
            return null;
        }

        if (_sentences.Count >= MostSentences)
        {
            return Why.TooMany;
        }

        if (text.Length is < 8 or > LongestSentence || text.Contains("://", StringComparison.Ordinal) || text.Contains("www.", StringComparison.OrdinalIgnoreCase) || text.IndexOfAny(['<', '>', '[', ']', '`', '|']) >= 0)
        {
            return Why.Shape;
        }

        var words = Quotes.Words(Quotes.Bare(claim.Quote));

        if (words is < Quotes.FewestWords or > Quotes.MostWords)
        {
            return Why.Length;
        }

        if (Find(claim) is not { } found)
        {
            return Why.Quote;
        }

        // The numbers are looked for in the words that stand in the document, not in what the model wrote as its quote
        var quote = Quotes.Text(found.Doc, found.Spans);

        var around = shelf.FirstOrDefault(d => d.Doc == found.Doc)?.Passages.FirstOrDefault(p => p.First <= found.Spans[0].Block && p.Last >= found.Spans[0].Block)?.Text ?? "";

        if (Figures.Unproven(text, quote, question, found.Doc.Name, around) is { } unproven)
        {
            return unproven;
        }

        var note = _notes.FirstOrDefault(n => n.Doc == found.Doc.Id && n.Spans.SequenceEqual(found.Spans)) ?? Add(found, quote);
        _said.Add(Plain.Of(text).Text);
        _sentences.Add(new Sentence(text, note.Number));
        return null;
    }

    /// <summary>Looks in the passage that the model named, then in the other passages it was given, and then in every document on the shelf.</summary>
    private Found? Find(Claim claim)
    {
        var named = claim.Passage >= 1 && claim.Passage <= passages.Count ? passages[claim.Passage - 1] : null;

        foreach (var passage in passages.OrderBy(p => p == named ? 0 : 1))
        {
            if (shelf.FirstOrDefault(d => d.Doc == passage.Doc)?.Find(claim.Quote, (passage.First, passage.Last)) is { } found && found.Spans[0].Block >= passage.First && found.Spans[0].Block <= passage.Last)
            {
                return found;
            }
        }

        return shelf.Select(d => d.Find(claim.Quote)).FirstOrDefault(f => f != null);
    }

    private Note Add(Found found, string quote)
    {
        var note = new Note(_notes.Count + 1, found.Doc.Id, found.Doc.Name, found.Page, found.Doc.Pages > 1, found.Spans[0].Block + 1, quote, found.Spans);
        _notes.Add(note);
        return note;
    }
}
