/// <summary>One paragraph or heading of a document.</summary>
/// <param name="Page">The page it is on, from 1. Text without form feeds is all page 1.</param>
public sealed record Block(int Page, bool IsHeading, string Text);

/// <summary>A document as the app keeps it: its words in order, and nothing of the file they came from.</summary>
public sealed record Doc(string Id, string Name, int Pages, IReadOnlyList<Block> Blocks)
{
    public int Chars => Blocks.Sum(b => b.Text.Length);
}

/// <summary>What a document may be at most. A file over a limit is refused, and the page states these numbers.</summary>
public sealed record DocLimits(int Pages = 200, int Chars = 400_000, int Least = 200)
{
    public static DocLimits Usual { get; } = new();

    /// <summary>The most characters that are laid out at all, gaps and running titles included. A text over it is refused before any work is done on it.</summary>
    public int RawChars => Chars * 4;
}

/// <summary>A document that can't be taken, with the words the person is told.</summary>
public sealed class DocException(string message) : Exception(message);

/// <summary>Turns the lines of a page into paragraphs and headings. Every step reads its text once, so the work grows with the length of the text and no faster.</summary>
public static class Layout
{
    /// <summary>A paragraph longer than this is cut where a sentence ends, so that every passage given to a model has a size.</summary>
    public const int LongestBlock = 1200;

    // The patterns of the layout have no look-around and are built so that their work grows with the length of a line and no faster, whatever the line is. The time is a last guard that a line does not reach
    private static readonly TimeSpan PatternTime = TimeSpan.FromSeconds(2);

    private static Regex Linear(string pattern, RegexOptions options = RegexOptions.None) => new(pattern, options | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, PatternTime);

    private static readonly Regex HeadingStart = Linear(@"^(#{1,4}\s+|[0-9]+(\.[0-9]+)*\.?\s+\p{Lu})");

    private static readonly Regex PageNumber = Linear(@"^\s*(page\s+)?[0-9]{1,4}(\s*(/|of)\s*[0-9]{1,4})?\s*$", RegexOptions.IgnoreCase);

    private static readonly Regex ListItem = Linear(@"^\s*([-•·▪◦*]|\(?[a-z0-9]{1,3}[.)])\s+", RegexOptions.IgnoreCase);

    /// <summary>The text of a file. A byte order mark says how it is written; without one it is UTF-8, or Windows-1252 when it is not valid UTF-8, as the files of older Windows programs are.</summary>
    public static string Decode(byte[] bytes)
    {
        if (bytes is [0xEF, 0xBB, 0xBF, ..])
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        if (bytes is [0xFF, 0xFE, ..] || bytes is [0xFE, 0xFF, ..])
        {
            return (bytes[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(bytes, 2, bytes.Length - 2);
        }

        // UTF-16 without a mark: in English text every other byte is zero
        var looked = Math.Min(bytes.Length, 4096) / 2;
        var (even, odd) = (0, 0);

        for (var i = 0; i < looked; i++)
        {
            even += bytes[i * 2] == 0 ? 1 : 0;
            odd += bytes[(i * 2) + 1] == 0 ? 1 : 0;
        }

        if (looked > 8 && Math.Max(even, odd) * 3 > looked)
        {
            return (odd > even ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(bytes);
        }

        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // Not UTF-8, so every byte is a letter of the old Western European table
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes);
        }
    }

    /// <summary>A document from text that a person pasted, or from a text file. A form feed begins a new page.</summary>
    /// <param name="stop">Ends the work between two pages or a few hundred lines.</param>
    public static Doc FromText(string id, string name, string text, DocLimits? limits = null, CancellationToken stop = default)
    {
        limits ??= DocLimits.Usual;

        if (text.Length > limits.RawChars)
        {
            throw TooLong(limits);
        }

        return FromPages(id, name, text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\f'), limits, stop, isPrinted: false);
    }

    private static DocException TooLong(DocLimits limits) => new($"The document is longer than {limits.Chars / 1000},000 characters, the most a document can have.");

    /// <summary>A document from the text of each page of a file, each as lines.</summary>
    /// <param name="stop">Ends the work between two pages or a few hundred lines.</param>
    /// <param name="isPrinted">The pages are those of a printed document (a PDF), which may have the number of the page as a line of its own at the top or the bottom. Typed or pasted text has none:
    /// its last line "4500" under "Total" is the total.</param>
    public static Doc FromPages(string id, string name, IReadOnlyList<string> pages, DocLimits? limits = null, CancellationToken stop = default, bool isPrinted = true)
    {
        limits ??= DocLimits.Usual;

        if (pages.Count > limits.Pages)
        {
            throw new DocException($"The document has {pages.Count} pages. The most is {limits.Pages}.");
        }

        // Before any line is looked at: a text far over the limit is not laid out to find that it is too long
        if (pages.Sum(p => (long)p.Length) > limits.RawChars)
        {
            throw TooLong(limits);
        }

        var blocks = new List<Block>();
        var chars = 0;
        var running = Running(pages);

        // A running line is left out of every page but the first that has it: "All prices in EUR, excl. VAT" at the foot of each page is said once, and is still said
        var kept = new HashSet<string>(StringComparer.Ordinal);

        for (var page = 0; page < pages.Count; page++)
        {
            stop.ThrowIfCancellationRequested();

            foreach (var block in Blocks(WithoutRunning(pages[page], page, running, kept), page + 1, stop, isPrinted))
            {
                chars += block.Text.Length;

                if (chars > limits.Chars)
                {
                    throw TooLong(limits);
                }

                blocks.Add(block);
            }
        }

        if (chars < limits.Least)
        {
            throw new DocException("There is hardly any text in the document. A scanned PDF is pictures of pages and has no words to read.");
        }

        return new Doc(id, name, pages.Count, blocks);
    }

    private const int Edge = 3;

    /// <summary>What repeats at the edges of the pages.</summary>
    /// <param name="Same">Lines that stand, letter for letter, on at least half of the pages.</param>
    /// <param name="Counting">Lines with one number in them that goes up with the page, such as "Handbook 12": the line with "#" for the number, and how far the number is from the page's.</param>
    private sealed record Repeats(HashSet<string> Same, Dictionary<string, int> Counting)
    {
        public static Repeats None { get; } = new([], []);
    }

    /// <summary>A line as running titles are compared: small letters, and "#" where its number stands. Null for a line without a letter, which is a row of figures and never a title.</summary>
    private static (string Text, string Shape, int? Number)? Title(string line)
    {
        var text = Clean(line).ToLowerInvariant();

        if (!text.Any(char.IsLetter))
        {
            return null;
        }

        var shape = new StringBuilder(text.Length);
        var (numbers, number) = (0, 0L);

        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsDigit(text[i]))
            {
                shape.Append(text[i]);
                continue;
            }

            numbers++;
            number = 0;

            for (; i < text.Length && char.IsDigit(text[i]); i++)
            {
                number = Math.Min((number * 10) + (text[i] - '0'), int.MaxValue);
            }

            i--;
            shape.Append('#');
        }

        return (text, shape.ToString(), numbers == 1 ? (int)number : null);
    }

    private static List<(int Index, string Line)> Edges(string[] lines)
    {
        var filled = lines.Select((line, index) => (Index: index, Line: line)).Where(l => l.Line.Trim().Length > 0).ToList();
        return filled.Count <= Edge * 2 ? filled : [.. filled.Take(Edge), .. filled.TakeLast(Edge)];
    }

    /// <summary>The lines that stand at the top or the bottom of at least half of the pages: the title and date that a PDF repeats on every page, the same each time or with the page's number in it.
    /// A row of a table and a heading whose number does not follow the pages are part of the text.</summary>
    private static Repeats Running(IReadOnlyList<string> pages)
    {
        if (pages.Count < 4)
        {
            return Repeats.None;
        }

        var same = new Dictionary<string, int>(StringComparer.Ordinal);
        var counting = new Dictionary<(string Shape, int Offset), int>();

        for (var page = 0; page < pages.Count; page++)
        {
            var titles = Edges(pages[page].Split('\n')).Select(e => Title(e.Line)).OfType<(string Text, string Shape, int? Number)>().ToList();

            foreach (var text in titles.Select(t => t.Text).Distinct(StringComparer.Ordinal))
            {
                same[text] = same.GetValueOrDefault(text) + 1;
            }

            foreach (var key in titles.Where(t => t.Number != null).Select(t => (t.Shape, t.Number!.Value - page)).Distinct())
            {
                counting[key] = counting.GetValueOrDefault(key) + 1;
            }
        }

        return new Repeats([.. same.Where(c => c.Value * 2 >= pages.Count).Select(c => c.Key)],
            counting.Where(c => c.Value * 2 >= pages.Count).GroupBy(c => c.Key.Shape, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Key.Offset, StringComparer.Ordinal));
    }

    private static string WithoutRunning(string text, int page, Repeats running, HashSet<string> kept)
    {
        if (running.Same.Count == 0 && running.Counting.Count == 0)
        {
            return text;
        }

        var lines = text.Split('\n');

        foreach (var (index, line) in Edges(lines))
        {
            if (Title(line) is not { } title)
            {
                continue;
            }

            if (title.Number is { } number && running.Counting.TryGetValue(title.Shape, out var offset) && number - page == offset)
            {
                lines[index] = "";
            }
            else if (running.Same.Contains(title.Text) && !kept.Add(title.Text))
            {
                lines[index] = "";
            }
        }

        return string.Join('\n', lines);
    }

    /// <summary>The paragraphs and headings of one page. A word that was cut at the end of a line is put together again.</summary>
    public static IEnumerable<Block> Blocks(string pageText, int page, CancellationToken stop = default, bool isPrinted = true)
    {
        var lines = pageText.Split('\n').Select(Clean).ToList();
        var widest = lines.Count == 0 ? 0 : lines.Max(l => l.Length);
        var now = new StringBuilder();
        var found = new List<Block>();

        // Whether the last word so far has a hyphen in it, before its last letter. It is kept up line by line, so the paragraph is never read again from its beginning
        var isHyphened = false;

        void End()
        {
            var text = now.ToString().Trim();
            now.Clear();
            isHyphened = false;

            if (text.Length == 0)
            {
                return;
            }

            if (IsHeading(text))
            {
                found.Add(new Block(page, true, text.TrimStart('#', ' ')));
                return;
            }

            found.AddRange(Cut(text).Select(part => new Block(page, false, part)));
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if (i % 512 == 0)
            {
                stop.ThrowIfCancellationRequested();
            }

            var line = lines[i];

            // A line that holds only the number of the page is no part of the text
            if (line.Length == 0 || (isPrinted && (i <= 1 || i >= lines.Count - 2) && PageNumber.IsMatch(line)))
            {
                End();
                continue;
            }

            if (now.Length > 0 && BeginsAnew(lines[i - 1], line, widest))
            {
                End();
            }

            Join(now, line, ref isHyphened);
        }

        End();
        return found;
    }

    /// <summary>A line without what does not print: a gap of any width is one space, and a control character, which a database can't keep either, is a space too. A tab between two figures becomes a bar,
    /// as between the cells of a table: "Mouse, tab, 40, tab, 149,00" is a quantity and a price, and with a space between them they would read as 40 149,00.</summary>
    private static string Clean(string line)
    {
        var clean = new StringBuilder(line.Length);
        var (hasTab, isAfterFigure) = (false, false);

        foreach (var c in line)
        {
            if (c is '\t' or '\u00A0' or ' ' || char.IsControl(c))
            {
                hasTab |= c == '\t';

                if (clean.Length > 0 && clean[^1] != ' ')
                {
                    isAfterFigure = char.IsDigit(clean[^1]);
                    clean.Append(' ');
                }

                continue;
            }

            if (hasTab && isAfterFigure && char.IsDigit(c) && clean.Length > 0 && clean[^1] == ' ')
            {
                clean.Append("| ");
            }

            hasTab = false;
            clean.Append(c);
        }

        return clean.ToString().TrimEnd();
    }

    /// <summary>Whether a line begins a new paragraph although no empty line stands before it, as in the text of a PDF.</summary>
    private static bool BeginsAnew(string before, string line, int widest)
    {
        if (line.StartsWith('#') || ListItem.IsMatch(line) || before.StartsWith('#') || IsRow(before) || IsRow(line))
        {
            return true;
        }

        // A short line that ends a sentence ends its paragraph, and a short line without an end is a heading unless the next line goes on in small letters. A full line goes on
        var isShort = before.Length < widest * 0.72;
        var isEnded = before.EndsWith('.') || before.EndsWith(':') || before.EndsWith('?') || before.EndsWith('!');
        return (isShort && isEnded && line.Length > 0 && !char.IsLower(line[0])) || (isShort && !isEnded && before.Length <= 60 && !char.IsLower(line[0]) && IsHeading(before));
    }

    private static void Join(StringBuilder now, string line, ref bool isHyphened)
    {
        var lastGap = line.LastIndexOf(' ');
        var isHyphenedHere = line.AsSpan(lastGap + 1, line.Length - lastGap - 2).Contains('-');

        if (now.Length == 0)
        {
            now.Append(line);
            isHyphened = isHyphenedHere;
            return;
        }

        // "docu-" and "ment" on the next line are one word. "well-" before a capital letter or a digit keeps its hyphen
        if (now.Length >= 2 && now[^1] is '-' or '\u00AD' or '\u2010' && char.IsLetter(now[^2]) && char.IsLower(line[0]))
        {
            // "one-size-fits-" and "all" keep their hyphen: a word that is written with hyphens was broken at one of them
            if (!isHyphened)
            {
                now.Length--;
            }

            now.Append(line);
            isHyphened = lastGap >= 0 ? isHyphenedHere : isHyphened || isHyphenedHere;
            return;
        }

        now.Append(' ').Append(line);
        isHyphened = isHyphenedHere;
    }

    private static readonly Regex Digits = Linear("[0-9]+");

    /// <summary>A row of a price table: cells with bars between them, or a line that ends in a figure and has figures in two places or more. A row is a paragraph of its own,
    /// so that the last figure of one row and the first of the next are never read as one number.</summary>
    public static bool IsRow(string line)
    {
        var text = line.TrimEnd();

        if (text.Length == 0 || text.Contains(" | ", StringComparison.Ordinal))
        {
            return text.Length > 0;
        }

        // The number of a clause at the beginning ("4.2 Delivery") is no figure of a row
        var body = HeadingStart.Match(text) is { Success: true } start ? text[(start.Length - 1)..] : text;
        return (char.IsDigit(text[^1]) || text[^1] is '\u20AC' or '$' or '\u00A3' or '%') && Digits.Count(body) >= 2;
    }

    /// <summary>A heading is short, is one line, and does not end as a sentence does.</summary>
    public static bool IsHeading(string text) =>
        text.StartsWith('#') || (!IsRow(text) && text.Length <= 80 && !text.Contains('\n') && text.Any(char.IsLetter) && !".,;:?!".Contains(text[^1]) && !ListItem.IsMatch(text)
                                 && (HeadingStart.IsMatch(text) || text.Split(' ').Length <= 9 && char.IsUpper(text.First(char.IsLetter))));

    /// <summary>Cuts a long paragraph where sentences end.</summary>
    private static IEnumerable<string> Cut(string text)
    {
        var from = 0;

        while (text.Length - from > LongestBlock)
        {
            var at = -1;

            for (var i = from + LongestBlock - 1; i > from + (LongestBlock / 3); i--)
            {
                if (text[i] == ' ' && ".?!;".Contains(text[i - 1]))
                {
                    at = i;
                    break;
                }
            }

            if (at < 0)
            {
                at = text.LastIndexOf(' ', from + LongestBlock - 1, LongestBlock);
            }

            if (at <= from)
            {
                // No gap in the whole stretch. The cut does not fall inside a character that is two code units long
                at = from + LongestBlock - (char.IsLowSurrogate(text[from + LongestBlock]) ? 1 : 0);
            }

            yield return text[from..at].Trim();
            from = at;

            while (from < text.Length && text[from] == ' ')
            {
                from++;
            }
        }

        if (from < text.Length)
        {
            yield return text[from..];
        }
    }
}
