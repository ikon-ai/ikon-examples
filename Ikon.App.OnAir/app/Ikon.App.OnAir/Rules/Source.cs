/// <summary>One numbered piece of the document. The hosts talk about passages, and every spoken turn is held to the passages of its segment.</summary>
/// <param name="Number">From 1, in the order of the document.</param>
public sealed record Passage(int Number, string Text);

/// <summary>A document as the programme uses it.</summary>
/// <param name="Site">The site a link's page came from, or empty for text that somebody pasted or uploaded.</param>
/// <param name="IsCut">The document was longer than the app reads, so its end is missing.</param>
public sealed record Source(string Title, string Site, IReadOnlyList<Passage> Passages, bool IsCut = false)
{
    public Passage? Find(int number) => number >= 1 && number <= Passages.Count ? Passages[number - 1] : null;

    public IEnumerable<string> TextsOf(IEnumerable<int> numbers) => numbers.Select(Find).Where(p => p != null).Select(p => p!.Text);
}

/// <summary>Turns raw text, pasted or read from a page, into passages.</summary>
public static partial class Sources
{
    /// <summary>What is read of a document. The rest is cut off, and the page says so.</summary>
    public const int Longest = 24_000;

    /// <summary>
    /// A text that fills the field to its limit has most likely lost its end there: the field takes no more, and a longer file is cut to fit it.
    /// It is told to its owner and marked on the sheet as cut.
    /// </summary>
    public static bool IsFull(string text) => text.Length >= Longest;

    /// <summary>Less than this is not enough to talk about.</summary>
    public const int Shortest = 400;

    public const int MostPassages = 60;
    public const int LongestTitle = 80;

    // A passage is about a paragraph. Longer paragraphs are split at the end of a sentence, shorter ones are joined
    private const int LongPassage = 620;
    private const int ShortPassage = 140;
    private const int ShortLine = 70;

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"!\[[^\]]*\]\([^)]*\)")]
    private static partial Regex MarkdownImage();

    // "costs rose.Revenue fell" is two sentences with a space missing, and no address
    [GeneratedRegex(@"(?<=\p{Ll})\.(?=\p{Lu}\p{Ll})")]
    private static partial Regex MissingSpace();

    [GeneratedRegex(@"[ \t\u00A0]+")]
    private static partial Regex Spaces();

    // The marks of footnotes and of a page's own controls, such as "[12]" and "[edit]"
    [GeneratedRegex(@"\[(?:\d{1,3}|edit|citation needed|note \d+)\]", RegexOptions.IgnoreCase)]
    private static partial Regex Footnote();

    [GeneratedRegex(@"(?<=[.!?])[""'”’)]*\s+(?=[""'“‘(]*[A-Z0-9])")]
    private static partial Regex SentenceEnd();

    /// <summary>
    /// One line of plain text: no marks of Markdown, no address of any kind (<see cref="Contact"/>), no control characters, and none of the marks that quote the document to a model.
    /// The cells of a table's row are kept apart by "; ", so two figures side by side stay two figures.
    /// </summary>
    public static string CleanLine(string line)
    {
        var text = MarkdownImage().Replace(line, "");
        text = MarkdownLink().Replace(text, "$1");
        text = MissingSpace().Replace(text, ". ");
        text = Contact.Address().Replace(text, "");
        text = Footnote().Replace(text, "");

        if (text.Contains('|'))
        {
            text = string.Join("; ", text.Split('|').Select(c => c.Trim()).Where(c => c.Length > 0));
        }

        var kept = new StringBuilder(text.Length);

        foreach (var c in text)
        {
            kept.Append(c switch
            {
                '«' or '»' => '"',
                '*' or '`' or '_' or '~' => ' ',
                _ when char.IsControl(c) => ' ',
                _ => c,
            });
        }

        return Spaces().Replace(kept.ToString(), " ").Trim().TrimStart('#', '>', '-', '•', '·', ' ').Trim();
    }

    /// <summary>A title that is one clean line of at most <see cref="LongestTitle"/> letters.</summary>
    public static string CleanTitle(string? title)
    {
        var line = CleanLine((title ?? "").Replace('\n', ' ').Replace('\r', ' '));
        return line.Length <= LongestTitle ? line : line[..LongestTitle].TrimEnd() + "…";
    }

    public static IReadOnlyList<string> Sentences(string text) => [.. SentenceEnd().Split(text).Select(s => s.Trim()).Where(s => s.Length > 0)];

    /// <summary>The passages of a text, in its order.</summary>
    /// <returns>The passages, and whether the end of the text was left out.</returns>
    public static (IReadOnlyList<Passage> Passages, bool IsCut) Split(string raw)
    {
        var isCut = raw.Length > Longest;
        var text = (isCut ? raw[..Longest] : raw).Replace("\r\n", "\n").Replace('\r', '\n');
        var paragraphs = new List<string>();
        var open = new StringBuilder();
        var lines = 0;

        void Close()
        {
            if (open.Length > 0)
            {
                paragraphs.Add(open.ToString());
                open.Clear();
            }

            lines = 0;
        }

        foreach (var rawLine in text.Split('\n'))
        {
            var line = CleanLine(rawLine);

            if (line.Length == 0)
            {
                Close();
                continue;
            }

            // A line without letters or digits is a rule or a row of marks
            if (!line.Any(char.IsLetterOrDigit))
            {
                continue;
            }

            if (open.Length > 0)
            {
                // A heading or a caption that stands on a line of its own above the text is a sentence of its own, or it would run into the next.
                // Only a paragraph's first line can be one, and only when the line below it is at least twice as long: text that merely wraps has lines of about one length
                var isHeading = lines == 1 && open.Length <= ShortLine && line.Length >= open.Length * 2 && !EndsSentence(open.ToString()) && char.IsUpper(open[0]) && char.IsUpper(line[0]);
                open.Append(isHeading ? ". " : " ");
            }

            open.Append(line);
            lines++;
        }

        Close();

        // Long paragraphs are split at sentence ends
        var pieces = new List<string>();

        foreach (var paragraph in paragraphs)
        {
            if (paragraph.Length <= LongPassage)
            {
                pieces.Add(paragraph);
                continue;
            }

            var piece = new StringBuilder();

            foreach (var sentence in Sentences(paragraph))
            {
                if (piece.Length > 0 && piece.Length + sentence.Length + 1 > LongPassage)
                {
                    pieces.Add(piece.ToString());
                    piece.Clear();
                }

                if (piece.Length > 0)
                {
                    piece.Append(' ');
                }

                piece.Append(sentence);

                // Text without sentence ends that this code knows, such as a transcript without full stops, is split at a word, so none of it is lost
                while (piece.Length > LongPassage * 2)
                {
                    var whole = piece.ToString();
                    var at = whole.LastIndexOf(' ', LongPassage, LongPassage / 2);
                    at = at > 0 ? at : LongPassage;
                    pieces.Add(whole[..at].TrimEnd());
                    piece.Clear();
                    piece.Append(whole[at..].TrimStart());
                }
            }

            if (piece.Length > 0)
            {
                pieces.Add(piece.ToString());
            }
        }

        // A heading or another short line goes with what follows it
        var joined = new List<string>();
        string? waiting = null;

        foreach (var piece in pieces)
        {
            var whole = waiting == null ? piece : EndsSentence(waiting) ? $"{waiting} {piece}" : $"{waiting}. {piece}";

            if (whole.Length < ShortPassage)
            {
                waiting = whole;
                continue;
            }

            joined.Add(whole);
            waiting = null;
        }

        if (waiting != null)
        {
            if (joined.Count > 0 && joined[^1].Length + waiting.Length < LongPassage * 2)
            {
                joined[^1] = $"{joined[^1]} {waiting}";
            }
            else
            {
                joined.Add(waiting);
            }
        }

        if (joined.Count > MostPassages)
        {
            isCut = true;
            joined.RemoveRange(MostPassages, joined.Count - MostPassages);
        }

        return ([.. joined.Select((t, i) => new Passage(i + 1, t))], isCut);
    }

    private static bool EndsSentence(string text) => text.Length > 0 && text[^1] is '.' or '!' or '?' or ':' or ';';

    /// <summary>Why a text can't be made into a programme, or null.</summary>
    public static string? WhyNot(IReadOnlyList<Passage> passages)
    {
        var letters = passages.Sum(p => p.Text.Length);
        return letters < Shortest || passages.Count < 2 ? "This text is too short to make a programme of. Paste a few paragraphs." : null;
    }

    /// <summary>A title for text that came without one: its first words.</summary>
    public static string TitleFrom(IReadOnlyList<Passage> passages)
    {
        var first = passages.Count == 0 ? "" : Sentences(passages[0].Text).FirstOrDefault() ?? "";
        var words = first.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var title = string.Join(' ', words.Take(8)).TrimEnd('.', ',', ':', ';');
        return title.Length == 0 ? "Untitled" : CleanTitle(words.Length > 8 ? title + "…" : title);
    }
}

/// <summary>What leads away from the studio: an address of any kind, or a telephone number. No host reads one out, and no question with one is shown.</summary>
public static partial class Contact
{
    /// <summary>A link, an email address, or a word, a dot and letters with nothing between them, such as "example.com" or "bit.ly/abc".</summary>
    [GeneratedRegex(@"https?:\S*|www\.\S+|\S+@\S+\.\S+|(?<![\p{L}\d.])[\p{L}\d][\p{L}\d\-]*(?:\.[\p{L}\d\-]+)*\.\p{L}{2,}(?:/\S*)?|\bdot (?:com|org|net|io|ai|co|app|dev|fi|uk|de|fr|eu)\b", RegexOptions.IgnoreCase)]
    public static partial Regex Address();

    [GeneratedRegex(@"(?<![\d.,])\+?\d(?:[ \-()./]{0,2}\d){6,}(?![.,]?\d)")]
    private static partial Regex Digits();

    public static bool HasAddress(string text) => Address().IsMatch(text);

    [GeneratedRegex(@"^[1-9]\d{0,2}(?: \d{3})+$")]
    private static partial Regex Thousands();

    /// <summary>A run of digits that is no figure: "040 123 4567", "+358401234567", and not "1 200 000", "1,200,000" or "2024-2025".</summary>
    public static bool HasPhone(string text)
    {
        foreach (Match match in Digits().Matches(text))
        {
            var run = match.Value;
            var digits = run.Count(char.IsAsciiDigit);
            var isMarked = run[0] is '+' or '0';

            if (run.Contains('.') || Thousands().IsMatch(run))
            {
                continue;
            }

            if (digits >= 9 || isMarked && digits >= 7)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>The addresses that a link may have, and the name a site is shown by.</summary>
public static class Sites
{
    public const int LongestLink = 600;

    /// <summary>Reads what somebody typed as a link.</summary>
    /// <returns>The address to read and the site's name, or why the link is not read.</returns>
    public static (Uri? Link, string Site, string? WhyNot) Read(string? typed)
    {
        const string no = "That doesn't look like a link to a public page.";
        var text = (typed ?? "").Trim();

        if (text.Length is 0 or > LongestLink || text.Any(char.IsWhiteSpace) || text.Any(char.IsControl))
        {
            return (null, "", no);
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var link) || link.Scheme != Uri.UriSchemeHttps && link.Scheme != Uri.UriSchemeHttp)
        {
            return (null, "", no);
        }

        // No name and password, no port of its own, and a host that is a name with a dot in it: never a number, a machine on a local network or a bare word
        if (link.UserInfo.Length > 0 || !link.IsDefaultPort || link.HostNameType != UriHostNameType.Dns)
        {
            return (null, "", no);
        }

        var host = link.IdnHost.ToLowerInvariant().TrimEnd('.');
        var labels = host.Split('.');

        if (labels.Length < 2 || labels.Any(l => l.Length == 0) || labels[^1].All(char.IsAsciiDigit) || labels[^1].Length < 2
            || labels[^1] is "local" or "localhost" or "internal" or "lan" or "home" or "corp" or "test" or "invalid" or "example" or "onion"
            || !host.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-'))
        {
            return (null, "", no);
        }

        var secure = new UriBuilder(link) { Scheme = Uri.UriSchemeHttps, Port = -1, Fragment = "" }.Uri;
        return (secure, host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host, null);
    }
}
