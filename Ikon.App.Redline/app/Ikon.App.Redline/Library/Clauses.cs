/// <summary>One clause, sub-clause, heading or loose paragraph of a version.</summary>
/// <param name="Index">Its place in the version, from 0.</param>
/// <param name="Number">The number it carries as written, without brackets and dots: "7.2", "a", "iv". Empty for a paragraph without one.</param>
/// <param name="Label">Where it stands, for a reader: "7.2(a)". A paragraph without a number has the label of the clause it stands under.</param>
/// <param name="Heading">The heading it stands under, or its own words when it is one.</param>
/// <param name="Text">Its words without the number.</param>
/// <param name="Parent">For an item of a list ("(a)", a bullet): the paragraph that introduces the list, or -1. The same item under another introduction can mean the opposite.</param>
public sealed record Unit(int Index, string Number, string Label, bool IsHeading, string Heading, string Text, int Parent = -1);

/// <summary>Splits a version into clauses by their numbers and headings.</summary>
public static partial class Clauses
{
    /// <summary>No pattern here runs longer than this on one paragraph.</summary>
    internal const int PatternTime = 500;

    private static readonly string[] Romans = ["i", "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix", "x", "xi", "xii", "xiii", "xiv", "xv", "xvi", "xvii", "xviii", "xix", "xx"];

    // "Section 7", "Article IV", "Schedule 2", "§ 3". The word has its capital and a gap after it: "clause 8 survives" in a sentence and "Party A" are none
    [GeneratedRegex(@"^(?:(?<word>Section|SECTION|Article|ARTICLE|Clause|CLAUSE|Part|PART|Schedule|SCHEDULE|Annex|ANNEX|Appendix|APPENDIX|Exhibit|EXHIBIT)\s+|(?<word>§)\s*)(?<n>\d{1,3}(?:\.\d{1,3})*|[IVXLC]{1,6}|[A-Z])(?![\p{L}\p{N}])(?<mark>\s*[.:)\u2013\u2014-](?=\s|$))?\s*", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Named { get; }

    // "7." "7.2." "7)" "7.2 "
    [GeneratedRegex(@"^(?<n>\d{1,3}(?:\.\d{1,3})*)(?:(?<mark>[.)])(?=\s|$)|(?<=\.\d{1,3})(?=\s|$))\s*", RegexOptions.None, PatternTime)]
    private static partial Regex Decimal { get; }

    // "7 Liability": a bare number counts only before a heading
    [GeneratedRegex(@"^(?<n>\d{1,3})\s+(?=\p{Lu})", RegexOptions.None, PatternTime)]
    private static partial Regex Bare { get; }

    // "B. Account Terms": a capital letter counts only before a heading
    [GeneratedRegex(@"^(?<n>[A-Z])\.\s+(?=\p{Lu})", RegexOptions.None, PatternTime)]
    private static partial Regex Chapter { get; }

    [GeneratedRegex(@"^[-•·▪◦*]\s+", RegexOptions.None, PatternTime)]
    private static partial Regex Bullet { get; }

    // "(a)" "(iv)" "(2)" "(A)"
    [GeneratedRegex(@"^\(\s*(?<n>[a-z]{1,2}|[ivxl]{1,5}|\d{1,2}|[A-Z])\s*\)\s*", RegexOptions.None, PatternTime)]
    private static partial Regex Bracketed { get; }

    // "a)" "b."
    [GeneratedRegex(@"^(?<n>[a-z])[.)]\s+", RegexOptions.None, PatternTime)]
    private static partial Regex Lettered { get; }

    // What makes the number before it an amount, a rate or a length of time: "30 Days", "2.5 % of the price", "(30) days", "1.5 million units", "10 to 12"
    [GeneratedRegex(@"^\s*(?:[%‰€$£¥]|per\s?cent\b|percent|(?:EUR|USD|GBP|CHF|SEK|NOK|DKK|JPY)\b|(?:(?:calendar|business|working|consecutive|full|whole|clear)\s+)?(?:hours?|days?|weeks?|months?|years?)\b|(?:hundred|thousand|million|billion|mio|bn)\b|(?:euros?|dollars?|pounds?|cents?|pence|kg|kilograms?|grams?|tonnes?|tons?|lbs?|km|metres?|meters?|cm|mm|litres?|liters?|bps)\b|(?-i:units?|pieces?|pcs|items?|copies|times|points?|users?|seats?|licen[cs]es|shares?|employees|persons?|people|minutes?|seconds?)\b|(?:or|and|to)\s+\d|[-\u2013]\s*\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Measure { get; }

    /// <summary>Whether what follows a number says that it counts something, so that it is no number of a clause.</summary>
    public static bool IsMeasured(string after) => Measure.IsMatch(after);

    /// <summary>The number that a line begins with, as it is written with its dots and brackets, or nothing. A figure before a unit, a currency or a number word is none.</summary>
    /// <param name="strict">Leave out a bare number before a word, which may as well be the middle of a sentence.</param>
    public static string NumberOf(string line, bool strict = false)
    {
        if (Named.Match(line) is { Success: true } named)
        {
            var rest = line[named.Length..];

            // "Clause 8 survives termination." is a sentence about clause 8. A heading, a mark or the end of the line has to follow
            return named.Groups["mark"].Success || rest.Length == 0 || IsHeading(rest) ? named.Value : "";
        }

        foreach (var shape in (Regex[])[Decimal, Bracketed, Lettered])
        {
            if (shape.Match(line) is { Success: true } found)
            {
                return char.IsDigit(found.Groups["n"].Value[0]) && IsMeasured(line[found.Length..]) ? "" : found.Value;
            }
        }

        if (Chapter.Match(line) is { Success: true } chapter && IsHeading(line[chapter.Length..]))
        {
            return chapter.Value;
        }

        return !strict && Bare.Match(line) is { Success: true } bare && !IsMeasured(line[bare.Length..]) && IsHeading(line[bare.Length..]) ? bare.Value : "";
    }

    /// <summary>The parts of the number that a line begins with, when nothing but its place among the other numbers says that it is one: "7.2 The cap" and "7 Liability" have no dot or bracket after them,
    /// and "7.2 kilograms" looks the same. Null for a line with another kind of number, or none.</summary>
    public static int[]? Unmarked(string line)
    {
        if (NumberOf(line).Length == 0 || Named.IsMatch(line))
        {
            return null;
        }

        var found = Decimal.Match(line) is { Success: true } dotted ? dotted : Bare.Match(line);
        return found.Success && !found.Groups["mark"].Success ? Parts(found.Groups["n"].Value) : null;
    }

    private static int[] Parts(string number) => [.. number.Split('.').Select(p => int.Parse(p, NumberStyles.None, CultureInfo.InvariantCulture))];

    /// <summary>Whether a number is the next one after the last: its successor ("3.2" after "3.1", "4" after "3.2"), or its first child ("3.1" after "3"). The first number of a text is 1 or 1.1.</summary>
    public static bool Follows(int[]? last, int[] own)
    {
        if (last == null)
        {
            return own is [1] or [1, 1];
        }

        if (own.Length == last.Length + 1)
        {
            return own[^1] is 0 or 1 && own.AsSpan(0, last.Length).SequenceEqual(last);
        }

        return own.Length <= last.Length && own[^1] == last[own.Length - 1] + 1 && own.AsSpan(0, own.Length - 1).SequenceEqual(last.AsSpan(0, own.Length - 1));
    }

    /// <summary>A heading is short, has no figure in it, and does not read as a sentence.</summary>
    public static bool IsHeading(string text)
    {
        text = text.Trim();

        if (text.Length is 0 or > 80 || !text.Any(char.IsLetter) || !char.IsUpper(text.First(char.IsLetter)) || text.Any(c => char.IsDigit(c) || "%€$£¥".Contains(c)))
        {
            return false;
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var body = text.TrimEnd('.');

        // "Definitions." and "Governing Law." are headings. "No refunds." is a clause: with a full stop, every word has to have its capital
        return words.Length <= 9 && !body.Any(c => ".;:?!".Contains(c)) && !body.EndsWith(',') && !body.EndsWith(':')
            && (text.Length == body.Length || (words.Length <= 4 && words.All(w => !char.IsLetter(w[0]) || char.IsUpper(w[0]))));
    }

    /// <summary>The clauses of a version, in order.</summary>
    public static IReadOnlyList<Unit> Of(Source source) => Of(source.Paragraphs);

    public static IReadOnlyList<Unit> Of(IReadOnlyList<string> paragraphs)
    {
        var units = new List<Unit>();
        var (root, chapter, top, number, letter, roman, heading, carried) = ("", "", "", "", "", "", "", "");

        // The last number of the main numbering, by which the next one without a dot or bracket is known as a number, and for each depth of a list the paragraph that introduced it
        int[]? last = null;
        var (above, aboveDigit, aboveLetter) = (-1, -1, -1);

        foreach (var paragraph in paragraphs)
        {
            // The mark of a list item is layout, and the same words with and without it are the same clause
            var trimmed = paragraph.Trim();
            var isBullet = carried.Length == 0 && Bullet.IsMatch(trimmed);
            var line = (carried + Bullet.Replace(trimmed, "")).Trim();
            carried = "";

            if (line.Length == 0)
            {
                continue;
            }

            var prefix = isBullet ? "" : NumberOf(line);

            // A figure is a number of a clause by its place among the numbers, never because it looks like one: "10.50" in a price table follows no "10.49"
            if (prefix.Length > 0 && Unmarked(line) is { } unmarked && !Follows(last, unmarked))
            {
                prefix = "";
            }

            var text = line[prefix.Length..].Trim();
            var own = "";

            // A number that stands on a line of its own belongs to the paragraph after it
            if (prefix.Length > 0 && text.Length == 0)
            {
                // "Schedule 2" is a heading by itself
                if (!Named.IsMatch(line))
                {
                    carried = line + " ";
                    continue;
                }

                text = line;
            }

            var depth = 1;

            if (prefix.Length > 0 && Named.Match(line) is { Success: true } named)
            {
                own = named.Groups["n"].Value;
                var word = named.Groups["word"].Value;
                var isMain = word.ToLowerInvariant() is "section" or "article" or "clause" or "§";

                // A schedule begins its own numbering, and its clauses carry its name
                root = isMain ? "" : $"{char.ToUpperInvariant(word[0])}{word[1..].ToLowerInvariant()} {own}";
                (chapter, top, number, letter, roman) = ("", root.Length > 0 ? "" : own, "", "", "");
                last = isMain && char.IsDigit(own[0]) ? Parts(own) : null;
                depth = 0;
            }
            else if (prefix.Length > 0 && Chapter.Match(line) is { Success: true } part && part.Value == prefix)
            {
                // "B." begins a part whose clauses count from 1 again, so they carry its letter: "B.3"
                own = prefix[..1];
                (chapter, top, number, letter, roman) = (own, "", "", "", "");
                last = null;
                depth = 0;
            }
            else if (prefix.Length > 0 && (Decimal.Match(line) is { Success: true } || Bare.Match(line) is { Success: true }))
            {
                own = Regex.Match(prefix, @"\d{1,3}(?:\.\d{1,3})*").Value;
                (top, number, letter, roman) = (own, "", "", "");
                last = Parts(own);
            }
            else if (prefix.Length > 0)
            {
                own = Regex.Match(prefix, @"[\p{L}\d]+").Value;

                if (char.IsDigit(own[0]))
                {
                    (number, letter, roman) = (own, "", "");
                    depth = 2;
                }
                else if (IsRoman(own, letter, roman))
                {
                    roman = own;
                    depth = 4;
                }
                else
                {
                    (letter, roman) = (own, "");
                    depth = 3;
                }
            }
            else if (isBullet)
            {
                depth = 3;
            }

            var isHeading = !isBullet && text.Length > 0 && (IsHeading(text) || (depth == 0 && text == line)) && roman.Length == 0 && letter.Length == 0 && number.Length == 0;

            if (prefix.Length == 0 && isHeading)
            {
                // A heading without a number ends the clause before it
                (number, letter, roman) = ("", "", "");
            }

            if (isHeading && (prefix.Length == 0 || !own.Contains('.')))
            {
                heading = text.TrimEnd('.');
            }

            var parent = depth switch { 2 => above, 3 => aboveDigit >= 0 ? aboveDigit : above, 4 => aboveLetter >= 0 ? aboveLetter : aboveDigit >= 0 ? aboveDigit : above, _ => -1 };

            // What introduces a list is a sentence. A heading introduces nothing that its items could be turned around by
            switch (depth)
            {
                case <= 1:
                    (above, aboveDigit, aboveLetter) = (isHeading ? -1 : units.Count, -1, -1);
                    break;
                case 2:
                    (aboveDigit, aboveLetter) = (units.Count, -1);
                    break;
                case 3 when !isBullet:
                    aboveLetter = units.Count;
                    break;
            }

            var label = $"{(root.Length > 0 && top.Length + chapter.Length > 0 ? root + ", " : root)}{chapter}{(chapter.Length > 0 && top.Length > 0 ? "." : "")}{top}{Wrap(number)}{Wrap(letter)}{Wrap(roman)}";
            units.Add(new Unit(units.Count, own, label, isHeading, heading, text, parent));
        }

        // A number at the very end has no paragraph after it, and is still words of the contract
        if (carried.Trim().Length > 0)
        {
            units.Add(new Unit(units.Count, "", "", false, heading, carried.Trim()));
        }

        return units;

        static string Wrap(string part) => part.Length == 0 ? "" : $"({part})";
    }

    /// <summary>Whether "(i)", "(v)" or "(x)" counts in Roman numerals, or is a letter of the alphabet.</summary>
    /// <param name="letter">The letter that the list above it is at, or nothing.</param>
    /// <param name="roman">The Roman numeral that was last, or nothing.</param>
    private static bool IsRoman(string own, string letter, string roman) => Array.IndexOf(Romans, own) >= 0 && own switch
    {
        "i" => letter != "h",
        "v" => roman == "iv",
        "x" => roman == "ix",
        _ => true,
    };
}

/// <summary>Words as they are compared: what a copy, a typist or a layout may change without changing a word is taken out first.</summary>
public static partial class Plain
{
    [GeneratedRegex(@"\s+", RegexOptions.None, Clauses.PatternTime)]
    private static partial Regex Gaps { get; }

    [GeneratedRegex(@"\s+(?=[,.;:!?)\]])|(?<=[(\[])\s+", RegexOptions.None, Clauses.PatternTime)]
    private static partial Regex GapAtMark { get; }

    /// <summary>The same characters with every kind of quote mark, dash and gap written one way, and what does not print taken out.</summary>
    public static string Chars(string text)
    {
        var plain = new StringBuilder(text.Length);

        foreach (var c in Whole(text).Normalize(NormalizationForm.FormKC))
        {
            switch (c)
            {
                case '\u2018' or '\u2019' or '\u201A' or '\u2032' or '`':
                    plain.Append('\'');
                    break;
                case '\u201C' or '\u201D' or '\u201E' or '\u2033' or '«' or '»':
                    plain.Append('"');
                    break;
                case '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2212':
                    plain.Append('-');
                    break;
                case '\u00A0' or '\u202F' or '\u2009' or '\t' or '\n' or '\r':
                    plain.Append(' ');
                    break;
                case '\u00AD' or '\u200B' or '\uFEFF':
                    break;
                default:
                    plain.Append(c);
                    break;
            }
        }

        return plain.ToString();
    }

    /// <summary>The text with every half of a character that lost its other half replaced. Half an emoji can't be compared, saved or sent.</summary>
    public static string Whole(string text)
    {
        StringBuilder? mended = null;

        for (var i = 0; i < text.Length; i++)
        {
            var isPair = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);

            if (char.IsSurrogate(text[i]) && !isPair)
            {
                (mended ??= new StringBuilder(text))[i] = '�';
            }

            i += isPair ? 1 : 0;
        }

        return mended?.ToString() ?? text;
    }

    /// <summary>The text without differences of layout: the width of gaps, the kind of quote mark and dash, ligatures, soft hyphens, a gap before a comma, and the mark it ends with.
    /// Capital letters stay, because a defined term is told from an ordinary word by its capital.</summary>
    public static string Of(string text) => GapAtMark.Replace(Gaps.Replace(Chars(text), " "), "").Trim().TrimEnd('.', ';', ',', ':').TrimEnd();
}
