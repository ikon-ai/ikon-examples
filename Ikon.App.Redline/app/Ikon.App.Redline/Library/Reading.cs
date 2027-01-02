using System.IO.Compression;
using System.Xml;

/// <summary>One version of a contract as the app keeps it: its paragraphs in order, and nothing of the file they came from.</summary>
/// <param name="Pages">How many pages the file had. Pasted text and Word files count as one.</param>
/// <param name="HasNotes">A Word file's footnotes and endnotes were read too, and stand after its text.</param>
public sealed record Source(string Name, int Pages, IReadOnlyList<string> Paragraphs, bool HasNotes = false)
{
    public int Chars => Paragraphs.Sum(p => p.Length);
}

/// <summary>What a version may be at most. More is refused, and the page states these numbers.</summary>
public sealed record SourceLimits(int Pages = 150, int Chars = 300_000, int Paragraphs = 3000, int Least = 200)
{
    public static SourceLimits Usual { get; } = new();

    /// <summary>The most characters that are taken in before the lines are put together. The layout drops running titles and gaps, so a text may be somewhat longer here than it is in the end.</summary>
    public int RawChars => Chars * 4;
}

/// <summary>A file or a text that can't be taken, with the words the person is told.</summary>
public sealed class SourceException(string message) : Exception(message);

/// <summary>Turns the lines of a file into paragraphs.</summary>
public static partial class Reading
{
    private const int Edge = 3;
    private const int LongestWord = 200;
    private const int PatternTime = Clauses.PatternTime;

    [GeneratedRegex(@"^\s*(?:page\s+)?(?<n>\d{1,4})(?:\s*(?:/|of)\s*\d{1,4})?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex PageNumber { get; }

    [GeneratedRegex(@"^\s*[-•·▪◦*]\s+", RegexOptions.None, PatternTime)]
    private static partial Regex Bullet { get; }

    [GeneratedRegex(@"\d+", RegexOptions.None, PatternTime)]
    private static partial Regex Digits { get; }

    [GeneratedRegex(" {2,}", RegexOptions.None, PatternTime)]
    private static partial Regex Gaps { get; }

    // A row of a table, an amount or a rate: two numbers on a line, or one with a currency or a per cent sign
    [GeneratedRegex(@"\d[\d.,]*\D+\d|[%€$£¥]|\b(?:EUR|USD|GBP|CHF|SEK|NOK|DKK|JPY)\b", RegexOptions.None, PatternTime)]
    private static partial Regex Amounts { get; }

    // A sentence that breaks off after one of these goes on: "under" and then "clause 3.5 within 10 days"
    [GeneratedRegex(@"(?:\b(?:and|or|to|of|under|in|by|within|than|at|for|with|the|a|an)|[,(])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Unfinished { get; }

    // After one of these, the number at the beginning of the next line is the clause that the sentence points at, whatever number it is
    [GeneratedRegex(@"(?:\b(?:sub-?)?(?:sections?|clauses?|articles?|paragraphs?|schedules?)|§)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Pointing { get; }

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
            // Not UTF-8, so every byte is a letter of the old Western European table: "€" and "£" stay two different signs
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes);
        }
    }

    /// <summary>A version from text that a person pasted, or from a text file. A form feed begins a new page.</summary>
    public static Source FromText(string name, string text, SourceLimits? limits = null, CancellationToken stop = default, bool hasNotes = false)
    {
        limits ??= SourceLimits.Usual;

        // Before anything is done with it: no later step works on more than this
        if (text.Length > limits.RawChars)
        {
            throw new SourceException($"This version is longer than {limits.Chars / 1000},000 characters, the most a version can have.");
        }

        return FromPages(name, text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\f'), limits, stop) with { HasNotes = hasNotes };
    }

    /// <summary>A version from the text of each page of a file, each as lines.</summary>
    /// <param name="stop">Ends the work between two lines.</param>
    public static Source FromPages(string name, IReadOnlyList<string> pages, SourceLimits? limits = null, CancellationToken stop = default)
    {
        limits ??= SourceLimits.Usual;

        if (pages.Count > limits.Pages)
        {
            throw new SourceException($"This version has {pages.Count} pages. The most is {limits.Pages}.");
        }

        if (pages.Sum(p => (long)p.Length) > limits.RawChars)
        {
            throw new SourceException($"This version is longer than {limits.Chars / 1000},000 characters, the most a version can have.");
        }

        var split = pages.Select(p => Plain.Whole(p).Split('\n')).ToList();
        var paragraphs = new List<string>();
        var chars = 0;
        var running = Running(split);
        var numbered = PageNumbers(split);

        // A paragraph that runs over the end of a page goes on at the top of the next one
        var lines = new List<string>();

        for (var p = 0; p < split.Count; p++)
        {
            stop.ThrowIfCancellationRequested();
            lines.AddRange(WithoutRunning(split[p], running, numbered.GetValueOrDefault(p, -1)));
            lines.Add("\f");
        }

        foreach (var paragraph in Paragraphs(lines, stop))
        {
            chars += paragraph.Length;

            if (chars > limits.Chars)
            {
                throw new SourceException($"This version is longer than {limits.Chars / 1000},000 characters, the most a version can have.");
            }

            if (paragraphs.Count >= limits.Paragraphs)
            {
                throw new SourceException($"This version has more than {limits.Paragraphs} paragraphs, the most a version can have.");
            }

            paragraphs.Add(paragraph);
        }

        if (chars < limits.Least)
        {
            throw new SourceException("There is hardly any text in this version. A scanned PDF is pictures of pages and has no words to read.");
        }

        return new Source(name, pages.Count, paragraphs);
    }

    private static string RunningKey(string line) => Digits.Replace(Clean(line), "#").ToLowerInvariant();

    private static List<(int Index, string Line)> Edges(string[] lines)
    {
        var filled = new List<(int Index, string Line)>();

        // The first and the last three lines that have something on them, without going over a page of empty lines more than once
        for (var i = 0; i < lines.Length && filled.Count < Edge; i++)
        {
            if (lines[i].AsSpan().Trim().Length > 0)
            {
                filled.Add((i, lines[i]));
            }
        }

        var first = filled.Count;

        for (var i = lines.Length - 1; i >= 0 && filled.Count < first + Edge && (first == 0 || i > filled[first - 1].Index); i--)
        {
            if (lines[i].AsSpan().Trim().Length > 0)
            {
                filled.Insert(first, (i, lines[i]));
            }
        }

        return filled;
    }

    /// <summary>Whether a line is words of the contract whatever stands around it: a row of a table, an amount, or the heading of a clause. Such a line is never left out as a running title.</summary>
    private static bool IsContent(string line) => Amounts.IsMatch(line) || Clauses.NumberOf(Clean(line)).Length > 0 || !line.Any(char.IsLetter);

    /// <summary>The lines that stand at the top or the bottom of at least half of the pages, whatever number they carry: the title and date that a PDF repeats on every page.
    /// Only lines with letters, and none that reads as a row of a table, an amount or a clause heading.</summary>
    public static HashSet<string> Running(IReadOnlyList<string> pages) => Running([.. pages.Select(p => p.Split('\n'))]);

    private static HashSet<string> Running(List<string[]> pages)
    {
        if (pages.Count < 4)
        {
            return [];
        }

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var page in pages)
        {
            foreach (var key in Edges(page).Where(e => !IsContent(e.Line)).Select(e => RunningKey(e.Line)).Distinct(StringComparer.Ordinal))
            {
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }

        return [.. counts.Where(c => c.Value * 2 >= pages.Count).Select(c => c.Key)];
    }

    /// <summary>For each page that has its page number at its edge: the index of that line. A lone number is a page number only when it counts up with the pages: the same line on at least half of them
    /// reads one more than on the page before. "Total price" and then "500" at the foot of a text is an amount, and stays.</summary>
    private static Dictionary<int, int> PageNumbers(List<string[]> pages)
    {
        var found = new Dictionary<int, int>();

        if (pages.Count < 2)
        {
            return found;
        }

        // By how far each candidate is ahead of its page: page numbers that count up all have the same lead
        var leads = new Dictionary<int, List<(int Page, int Line)>>();

        for (var p = 0; p < pages.Count; p++)
        {
            foreach (var (index, line) in Edges(pages[p]))
            {
                if (PageNumber.Match(line) is { Success: true } number && int.TryParse(number.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                {
                    (leads.TryGetValue(value - p, out var list) ? list : leads[value - p] = []).Add((p, index));
                }
            }
        }

        foreach (var (page, line) in leads.Values.Where(l => l.Select(c => c.Page).Distinct().Count() * 2 >= pages.Count && l.Count >= 2).SelectMany(l => l))
        {
            found.TryAdd(page, line);
        }

        return found;
    }

    private static IEnumerable<string> WithoutRunning(string[] lines, HashSet<string> running, int pageNumber)
    {
        var dropped = new HashSet<int>();

        if (pageNumber >= 0)
        {
            dropped.Add(pageNumber);
        }

        if (running.Count > 0)
        {
            dropped.UnionWith(Edges(lines).Where(e => !IsContent(e.Line) && running.Contains(RunningKey(e.Line))).Select(e => e.Index));
        }

        return dropped.Count == 0 ? lines : lines.Where((_, index) => !dropped.Contains(index));
    }

    /// <summary>The paragraphs of a text given as lines. An empty line ends a paragraph, and so does a line that begins with a clause number.
    /// A word that was cut at the end of a line is put together again.</summary>
    public static IEnumerable<string> Paragraphs(IReadOnlyList<string> rawLines, CancellationToken stop = default)
    {
        var lines = rawLines.Select(l => l == "\f" ? l : Clean(l)).ToList();
        var widest = lines.Count == 0 ? 0 : lines.Max(l => l.Length);

        // For each line, the next one that has words, and whether a page ends before it. Looked up once, so that a million empty lines are gone over once
        var (nextWords, turns) = (new int[lines.Count], new bool[lines.Count]);

        for (var (i, next, turn) = (lines.Count - 1, -1, false); i >= 0; i--)
        {
            (nextWords[i], turns[i]) = (next, turn);

            if (lines[i] == "\f")
            {
                turn = true;
            }
            else if (lines[i].Length > 0)
            {
                (next, turn) = (i, false);
            }
        }

        var now = new StringBuilder();
        var (before, isTurned, lastWord) = ("", false, 0);
        int[]? lastNumber = null;

        for (var i = 0; i < lines.Count; i++)
        {
            if ((i & 1023) == 0)
            {
                stop.ThrowIfCancellationRequested();
            }

            var line = lines[i];

            // The end of a page does not end a paragraph by itself
            if (line == "\f")
            {
                isTurned = true;
                continue;
            }

            if (line.Length == 0)
            {
                // Empty lines at the top of a page do not end a paragraph, because that was already decided at the bottom of the page before
                if (now.Length > 0 && !isTurned && !GoesOnOverleaf(lines, nextWords[i], turns[i] || isTurned, before, lastNumber))
                {
                    yield return now.ToString();
                    now.Clear();
                }

                continue;
            }

            if (now.Length > 0 && BeginsAnew(before, line, widest, lastNumber))
            {
                yield return now.ToString();
                now.Clear();
            }

            if (now.Length == 0 && Clauses.NumberOf(line).Length > 0 && Numbered(line) is { } own)
            {
                lastNumber = own;
            }

            lastWord = Join(now, line, lastWord);
            (before, isTurned) = (line, false);
        }

        if (now.Length > 0)
        {
            yield return now.ToString();
        }
    }

    [GeneratedRegex(@"^\d{1,3}(?:\.\d{1,3})*", RegexOptions.None, PatternTime)]
    private static partial Regex Leading { get; }

    /// <summary>The parts of the decimal number that a line begins with, or null.</summary>
    private static int[]? Numbered(string line) => Leading.Match(line) is { Success: true } found ? [.. found.Value.Split('.').Select(p => int.Parse(p, NumberStyles.None, CultureInfo.InvariantCulture))] : null;

    /// <summary>Whether a line begins a clause by its number. After a line that broke off in the middle of a sentence, a number without a dot or bracket after it does so only when it is the next number in order:
    /// "under" and then "3.5 within 10 days" is a pointer that the line was wrapped before.</summary>
    private static bool IsNumbered(string before, string line, int[]? lastNumber)
    {
        if (Clauses.NumberOf(line, strict: true).Length == 0)
        {
            return false;
        }

        if (Pointing.IsMatch(before))
        {
            return false;
        }

        var isBrokenOff = before.Length > 0 && !".:;?!".Contains(before[^1]) && (Unfinished.IsMatch(before) || char.IsLower(line[Clauses.NumberOf(line, strict: true).Length..].TrimStart().FirstOrDefault('A')));
        return !isBrokenOff || Clauses.Unmarked(line) is not { } unmarked || Clauses.Follows(lastNumber, unmarked);
    }

    /// <summary>Whether the gap at this line is the bottom of a page in the middle of a sentence: nothing but empty lines up to the next page, an unfinished line before it, and no new clause after it.</summary>
    private static bool GoesOnOverleaf(List<string> lines, int next, bool isOverleaf, string before, int[]? lastNumber) =>
        next >= 0 && isOverleaf && !".:;?!".Contains(before[^1]) && !IsNumbered(before, lines[next], lastNumber) && !IsHeadingLine(before);

    private static string Clean(string line) => Gaps.Replace(line.Replace('\t', ' ').Replace('\u00A0', ' ').Replace("\0", ""), " ").Trim();

    /// <summary>Whether a line begins a new paragraph although no empty line stands before it, as in the text of a PDF.</summary>
    private static bool BeginsAnew(string before, string line, int widest, int[]? lastNumber)
    {
        if (IsNumbered(before, line, lastNumber) || Bullet.IsMatch(line))
        {
            return true;
        }

        // A short line that ends a sentence ends its paragraph, and a short line without an end is a heading unless the next line goes on in small letters. A full line goes on
        var isShort = before.Length < widest * 0.72;
        var isEnded = before.EndsWith('.') || before.EndsWith(':') || before.EndsWith('?') || before.EndsWith('!') || before.EndsWith(';');
        return (isShort && isEnded && !char.IsLower(line[0])) || (isShort && !isEnded && before.Length <= 60 && !char.IsLower(line[0]) && IsHeadingLine(before));
    }

    /// <summary>Whether a line is a heading, with or without a number before it.</summary>
    private static bool IsHeadingLine(string line) => Clauses.IsHeading(line[Clauses.NumberOf(line).Length..]);

    /// <param name="lastWord">Where the last word of the paragraph begins.</param>
    /// <returns>Where the last word begins now.</returns>
    private static int Join(StringBuilder now, string line, int lastWord)
    {
        var inLine = line.LastIndexOf(' ') + 1;

        if (now.Length == 0)
        {
            now.Append(line);
            return inLine;
        }

        // "docu-" and "ment" on the next line are one word. "well-" before a capital letter or a digit keeps its hyphen
        if (now.Length >= 2 && now[^1] is '-' or '\u00AD' or '\u2010' && char.IsLetter(now[^2]) && char.IsLower(line[0]))
        {
            // A word that is written with hyphens was broken at one of them, and keeps it. Only the last word is looked at, never the whole paragraph again
            var isHyphened = false;

            // No word is longer than this. Letters without a gap beyond it are no word that was written with hyphens
            for (var i = Math.Max(lastWord, now.Length - LongestWord); i < now.Length - 1 && !isHyphened; i++)
            {
                isHyphened = now[i] == '-';
            }

            if (!isHyphened)
            {
                now.Length--;
            }

            var joinedAt = now.Length;
            now.Append(line);
            return inLine > 0 ? joinedAt + inLine : lastWord;
        }

        now.Append(' ').Append(line);
        return now.Length - line.Length + inLine;
    }
}

/// <summary>Takes the paragraphs out of a Word file (.docx), on this server. A Word file is a zip whose XML parts hold the text.</summary>
public static class Docx
{
    /// <summary>The text parts of a Word file are read up to this size once unpacked, all together, however small the file is, so a file made to unpack into gigabytes is stopped.</summary>
    public const int LargestPart = 24 * 1024 * 1024;

    /// <summary>No Word file nests its elements deeper than a few dozen. A file made of a million elements one inside the other is stopped here.</summary>
    public const int DeepestXml = 200;

    /// <summary>A real Word file has a few dozen parts.</summary>
    public const int MostParts = 2000;

    // The text itself, and the notes that it points at. A price "excluding VAT" in a footnote is part of the contract
    private static readonly string[] Parts = ["word/document.xml", "word/footnotes.xml", "word/endnotes.xml"];

    /// <returns>The paragraphs, with an empty line between them, and after them those of the footnotes and endnotes. Numbers that Word counts by itself are not in the file's text and so not here.
    /// What a tracked change took out is left out: the version is read as if every tracked change had been accepted.</returns>
    /// <param name="stop">Ends the work between two elements.</param>
    public static (string Text, bool HasNotes) Read(byte[] file, int largestPart = LargestPart, CancellationToken stop = default)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);

            if (zip.Entries.Count > MostParts)
            {
                throw new SourceException("This Word file has too many parts to read.");
            }

            if (zip.GetEntry(Parts[0]) == null)
            {
                throw new SourceException("This file is not a Word document. Save it as .docx, or paste the text.");
            }

            var (text, left, hasNotes) = (new StringBuilder(), (long)largestPart, false);

            foreach (var name in Parts)
            {
                if (zip.GetEntry(name) is not { } part)
                {
                    continue;
                }

                var before = text.Length;
                left -= ReadPart(part, text, left, stop);
                hasNotes |= name != Parts[0] && text.Length > before && text.ToString(before, text.Length - before).Any(char.IsLetterOrDigit);
            }

            return (text.ToString(), hasNotes);
        }
        catch (Exception e) when (e is not SourceException and not OperationCanceledException)
        {
            throw new SourceException("This Word file can't be read. It may be damaged or locked with a password.");
        }
    }

    public static string Text(byte[] file, int largestPart = LargestPart, CancellationToken stop = default) => Read(file, largestPart, stop).Text;

    /// <returns>How many bytes the part unpacked to.</returns>
    private static long ReadPart(ZipArchiveEntry part, StringBuilder text, long most, CancellationToken stop)
    {
        using var packed = part.Open();
        var xml = new MemoryStream();
        var buffer = new byte[81920];
        int read;

        // The size a zip states for a part can be a lie, so the bytes are counted as they come out
        while ((read = packed.Read(buffer, 0, buffer.Length)) > 0)
        {
            stop.ThrowIfCancellationRequested();

            if (xml.Length + read > most)
            {
                throw new SourceException("This Word file is too large to read.");
            }

            xml.Write(buffer, 0, read);
        }

        xml.Position = 0;
        using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = most, IgnoreComments = true, IgnoreProcessingInstructions = true });
        var (deleted, isText, nodes) = (0, false, 0);

        while (reader.Read())
        {
            if ((++nodes & 4095) == 0)
            {
                stop.ThrowIfCancellationRequested();
            }

            if (reader.Depth > DeepestXml)
            {
                throw new SourceException("This Word file is nested too deeply to read.");
            }

            switch (reader.NodeType)
            {
                case XmlNodeType.Element when deleted > 0 || reader.LocalName is "del" or "moveFrom":
                    // What a tracked change took out is no part of the version
                    deleted += reader.IsEmptyElement ? 0 : 1;
                    break;
                case XmlNodeType.Element:
                    switch (reader.LocalName)
                    {
                        case "t":
                            isText = !reader.IsEmptyElement;
                            break;
                        case "tab":
                            text.Append(' ');
                            break;
                        case "br" or "cr":
                            text.Append('\n');
                            break;
                        case "noBreakHyphen":
                            text.Append('-');
                            break;
                    }

                    break;
                case XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace when isText && deleted == 0:
                    text.Append(reader.Value);
                    break;
                case XmlNodeType.EndElement when deleted > 0:
                    deleted--;
                    break;
                case XmlNodeType.EndElement:
                    isText = false;

                    if (reader.LocalName is "p")
                    {
                        text.Append("\n\n");
                    }

                    break;
            }
        }

        return xml.Length;
    }
}
