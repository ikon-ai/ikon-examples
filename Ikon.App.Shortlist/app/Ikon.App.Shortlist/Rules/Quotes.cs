/// <summary>Text with everything taken out that a copy may change without changing a word: how wide a gap is, which kind of quote mark or dash stands, capital letters, and a hyphen where a line broke.</summary>
/// <param name="Text">The plain text.</param>
/// <param name="From">For each character of the plain text, where it stood in the text it was made from.</param>
public sealed record Plain(string Text, int[] From)
{
    public static Plain Of(string text)
    {
        var plain = new StringBuilder(text.Length);
        var from = new List<int>(text.Length);

        void Add(char c, int at)
        {
            plain.Append(c);
            from.Add(at);
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            switch (c)
            {
                // A soft hyphen and marks of no width are not there for a reader
                case '\u00AD' or '\u200B' or '\u200C' or '\u200D' or '\uFEFF':
                    continue;
                case '\uFB00':
                    Add('f', i);
                    Add('f', i);
                    continue;
                case '\uFB01':
                    Add('f', i);
                    Add('i', i);
                    continue;
                case '\uFB02':
                    Add('f', i);
                    Add('l', i);
                    continue;
                case '\uFB03':
                    Add('f', i);
                    Add('f', i);
                    Add('i', i);
                    continue;
                case '\uFB04':
                    Add('f', i);
                    Add('f', i);
                    Add('l', i);
                    continue;
            }

            if (char.IsWhiteSpace(c))
            {
                // A gap of any width is one space, and there is none at the beginning
                if (plain.Length > 0 && plain[^1] != ' ')
                {
                    Add(' ', i);
                }

                continue;
            }

            c = c switch
            {
                '\u201C' or '\u201D' or '\u201E' or '\u201F' or '\u00AB' or '\u00BB' or '\u2033' => '"',
                '\u2018' or '\u2019' or '\u201A' or '\u201B' or '\u2032' or '`' or '\u00B4' => '\'',
                '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2212' => '-',
                _ => char.ToLowerInvariant(c),
            };

            // "docu- ment": a hyphen that a line break left behind. Both the document and a quote lose it, so they still match
            if (plain.Length >= 3 && plain[^1] == ' ' && plain[^2] == '-' && char.IsLetter(plain[^3]) && char.IsLower(text[i]))
            {
                plain.Length -= 2;
                from.RemoveRange(from.Count - 2, 2);
            }

            // No gap before a mark that closes: "word ," is "word,"
            if (plain.Length > 0 && plain[^1] == ' ' && ",.;:!?)".Contains(c))
            {
                plain.Length--;
                from.RemoveAt(from.Count - 1);
            }

            Add(c, i);
        }

        if (plain.Length > 0 && plain[^1] == ' ')
        {
            plain.Length--;
            from.RemoveAt(from.Count - 1);
        }

        return new Plain(plain.ToString(), [.. from]);
    }
}

/// <summary>A stretch of one block: the words a cell lights.</summary>
public sealed record Span(int Block, int Start, int End);

/// <summary>Where a quote stands in a document.</summary>
public sealed record Found(Doc Doc, IReadOnlyList<Span> Spans)
{
    public int Page => Doc.Blocks[Spans[0].Block].Page;
}

/// <summary>A document made ready for looking things up in it. Building it reads the whole document once.</summary>
public sealed class Indexed
{
    // How much of the document is read on each side of a quote's edge, to see whether a number or a date runs over it
    private const int Beside = 80;

    private readonly Plain _plain;
    private readonly int[] _starts;
    private readonly string _all;

    public Indexed(Doc doc)
    {
        Doc = doc;
        _starts = new int[doc.Blocks.Count];
        var all = new StringBuilder();

        for (var i = 0; i < doc.Blocks.Count; i++)
        {
            _starts[i] = all.Length;
            all.Append(doc.Blocks[i].Text).Append('\n');
        }

        _all = all.ToString();
        _plain = Plain.Of(_all);
        Passages = Chunks.Of(doc);
        Clauses = Numbering.Of(doc);
    }

    public Doc Doc { get; }

    public IReadOnlyList<Passage> Passages { get; }

    /// <summary>For each paragraph that begins with the number of a clause ("6.4 Every laptop"): how many characters that number takes. It is no figure of the paragraph.</summary>
    public IReadOnlyDictionary<int, int> Clauses { get; }

    /// <summary>Finds a quote word for word, between whole words and whole numbers. A quote may run over the end of a paragraph into the next one.</summary>
    public Found? Find(string quote)
    {
        var wanted = Plain.Of(Quotes.Bare(quote)).Text;

        if (wanted.Length == 0)
        {
            return null;
        }

        var found = -1;

        for (var at = _plain.Text.IndexOf(wanted, StringComparison.Ordinal); at >= 0 && found < 0; at = _plain.Text.IndexOf(wanted, at + 1, StringComparison.Ordinal))
        {
            found = IsWhole(at, wanted.Length) ? at : -1;
        }

        return found < 0 ? null : new Found(Doc, Spans(_plain.From[found], _plain.From[found + wanted.Length - 1] + 1));
    }

    private bool IsWhole(int at, int length)
    {
        var text = _plain.Text;
        var before = at == 0 || !char.IsLetterOrDigit(text[at - 1]) || !char.IsLetterOrDigit(text[at]);
        var end = at + length;

        if (!before || !(end >= text.Length || !char.IsLetterOrDigit(text[end]) || !char.IsLetterOrDigit(text[end - 1])))
        {
            return false;
        }

        // "5%" is not in "0.5%", "Orders over 10" is not in "Orders over 10 000 euros", and "two hundred" is not in "two hundred and fifty"
        return !CutsAFigure(_plain.From[at]) && !CutsAFigure(_plain.From[end - 1] + 1);
    }

    /// <summary>Whether a number or a date of the document runs over a place in it. The document's own text is read, with its capital letters, which tell "May" from "may".</summary>
    private bool CutsAFigure(int place)
    {
        var from = Math.Max(0, place - Beside);
        var to = Math.Min(_all.Length, place + Beside);

        // The stretch begins and ends between words, and stays in its paragraphs' lines
        while (from > 0 && from < place && !char.IsWhiteSpace(_all[from - 1]))
        {
            from++;
        }

        while (to < _all.Length && to > place && !char.IsWhiteSpace(_all[to]))
        {
            to--;
        }

        return Figures.Splits(_all[from..to], place - from);
    }

    private int BlockAt(int position)
    {
        var index = Array.BinarySearch(_starts, position);
        return index >= 0 ? index : ~index - 1;
    }

    private List<Span> Spans(int start, int end)
    {
        var spans = new List<Span>();

        for (var block = BlockAt(start); block < _starts.Length && _starts[block] < end; block++)
        {
            var length = Doc.Blocks[block].Text.Length;
            var (from, to) = (Math.Max(0, start - _starts[block]), Math.Min(length, end - _starts[block]));

            if (to > from)
            {
                spans.Add(new Span(block, from, to));
            }
        }

        return spans;
    }
}

public static partial class Quotes
{
    /// <summary>A quote without the marks and dots that a model puts around it.</summary>
    public static string Bare(string quote) => quote.Trim().Trim('"', '\'', '\u201C', '\u201D', '\u2018', '\u2019', '\u00AB', '\u00BB', '\u2026', ' ').TrimEnd('.', ',', ';', ':').TrimStart('.', ',', ';', ':', ' ');

    public static int Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));

    /// <summary>The words of a document that some spans cover, each paragraph's part after the other.</summary>
    public static string Text(Doc doc, IEnumerable<Span> spans) => string.Join(" ", spans.Select(s => doc.Blocks[s.Block].Text[s.Start..s.End]));
}

/// <summary>Finds the numbers of clauses. A number at the beginning of a paragraph is one by its place in the numbering, never by its value: "6.4" after "6.3", "3." after "2.".
/// "40 laptops" after clause 1 is a quantity, and so is anything that does not follow the clause before it.</summary>
public static class Numbering
{
    /// <returns>For each paragraph that begins with a clause number: the length of the number with the gap after it.</returns>
    public static IReadOnlyDictionary<int, int> Of(Doc doc)
    {
        var found = new Dictionary<int, int>();
        int[]? last = null;

        for (var i = 0; i < doc.Blocks.Count; i++)
        {
            if (Label(doc.Blocks[i].Text) is not var (parts, length) || !Follows(parts, last))
            {
                continue;
            }

            found[i] = length;
            last = parts;
        }

        return found;
    }

    /// <summary>"6.4 ", "3. " or "2) " before a letter. One number by itself needs its dot or bracket: "40 laptops" has none.</summary>
    private static (int[] Parts, int Length)? Label(string text)
    {
        var (parts, at) = (new List<int>(), 0);

        while (parts.Count < 6)
        {
            var from = at;

            while (at < text.Length && at - from < 4 && text[at] is >= '0' and <= '9')
            {
                at++;
            }

            if (at == from)
            {
                break;
            }

            parts.Add(int.Parse(text.AsSpan(from, at - from), NumberStyles.None, CultureInfo.InvariantCulture));

            if (at + 1 < text.Length && text[at] == '.' && text[at + 1] is >= '0' and <= '9')
            {
                at++;
                continue;
            }

            break;
        }

        var isClosed = at < text.Length && text[at] is '.' or ')';
        at += isClosed ? 1 : 0;

        if (parts.Count == 0 || (parts.Count == 1 && !isClosed) || at >= text.Length || text[at] != ' ')
        {
            return null;
        }

        while (at < text.Length && text[at] == ' ')
        {
            at++;
        }

        return at < text.Length && char.IsLetter(text[at]) ? ([.. parts], at) : null;
    }

    private static bool Follows(int[] parts, int[]? last)
    {
        if (last == null)
        {
            return parts[^1] is 0 or 1;
        }

        // The next of the same depth, the first of one deeper, or the next of a level above
        return (parts.Length == last.Length && parts[..^1].SequenceEqual(last[..^1]) && parts[^1] == last[^1] + 1)
            || (parts.Length == last.Length + 1 && parts[..^1].SequenceEqual(last) && parts[^1] is 0 or 1)
            || (parts.Length < last.Length && parts[..^1].SequenceEqual(last[..(parts.Length - 1)]) && parts[^1] == last[parts.Length - 1] + 1);
    }
}
