/// <summary>Which mark an offer writes its decimals with, as far as its own numbers show it.</summary>
public enum Marks
{
    /// <summary>The offer has no number that settles it, or has both kinds.</summary>
    Unknown,

    /// <summary>"1.149,00": a comma before the decimals, so a dot groups thousands.</summary>
    Comma,

    /// <summary>"1,149.00": a point before the decimals, so a comma groups thousands.</summary>
    Point,
}

/// <summary>How an offer writes its numbers, amounts and dates, as far as the offer itself shows it. Nothing here is assumed: what the offer does not show stays open.</summary>
/// <param name="GroupsWithGaps">The offer has a number such as "10 000" or "45 060,00", which can only be one number. Then "40 149,00" is one number in it too.</param>
/// <param name="Dollar">The one kind of dollar that the offer names ("USD", "AUD", "CAD"), or null when it names none or several.</param>
/// <param name="IsDayFirst">Whether its dates in figures begin with the day, when one of them shows it ("22.02.2027") and none shows the opposite. Null when no date settles it.</param>
public sealed record Writing(Marks Marks = Marks.Unknown, bool GroupsWithGaps = false, string? Dollar = null, bool? IsDayFirst = null)
{
    public static Writing Unknown { get; } = new();

    public static implicit operator Writing(Marks marks) => new(marks);
}

/// <summary>Why a written number has more than one reading, or none.</summary>
public enum Doubt
{
    None,

    /// <summary>One mark with three digits behind it: "1.200" is 1200 or 1.2.</summary>
    Mark,

    /// <summary>A gap that may group thousands or divide two numbers: "40 149,00" is 40,149.00, or a quantity of 40 beside 149.00.</summary>
    Gap,

    /// <summary>It can't be read as one number: it is too long, or a letter after it may be a unit or a million ("5m").</summary>
    Unreadable,
}

/// <summary>A number as it stands in a text.</summary>
/// <param name="End">Where it ends, with a word that multiplies it ("45k", "1.2 million").</param>
/// <param name="Readings">Every value it can have. One, or those that the text alone can't choose between. None when it can't be read as one number.</param>
/// <param name="Forms">Every way of writing that names this number, without gaps: the whole of it, and for a number with a gap that may divide two numbers, what stands after the gap.</param>
/// <param name="Thousands">For a number with one mark and three digits behind it: its value when the mark groups thousands, whatever the offer's other numbers say. Money for everything is read so.</param>
/// <param name="Pair">For the end of a range ("10-12 days", "EUR 900 to 1,100"): where the other end is in the list. Otherwise -1.</param>
/// <param name="IsLoose">A word before it says that it is no exact figure: "from", "starting at", "about", "up to".</param>
public sealed record Number(int Start, int End, IReadOnlyList<decimal> Readings, IReadOnlyList<string> Forms, Doubt Doubt = Doubt.None, decimal? Thousands = null, int Pair = -1, bool IsLoose = false, bool IsWord = false);

/// <summary>A number in the unit that a requirement counts in.</summary>
/// <param name="Sum">The arithmetic, when the offer counts in another unit.</param>
/// <param name="Unit">The unit that stands after the number, when the code knows it: "month", "gb", "%". Empty otherwise.</param>
public sealed record Measured(decimal Value, string Sum, string Unit);

/// <summary>Reads numbers exactly as they are written, and never chooses between two readings: it returns both.</summary>
public static partial class Numbers
{
    // The last guard only. The work of every pattern here is bounded by the length of its text: each is run on one line, of at most LongestLine characters
    private const int PatternTime = 2000;

    /// <summary>The most of one line that is looked at. A line of an offer is a paragraph of at most 1,200 characters.</summary>
    public const int LongestLine = 4000;

    /// <summary>A number with more digits than this is no amount and no count.</summary>
    public const int MostDigits = 15;

    // "45 960,00" with gaps between groups of three, or digits with marks between them. At most six groups: more is no number
    [GeneratedRegex(@"[0-9]{1,3}(?:[ \u00A0\u202F][0-9]{3}){1,6}(?![0-9])(?:[.,][0-9]+)?|[0-9]+(?:[.,'\u2019][0-9]+)*", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Token { get; }

    // One mark with exactly three digits behind it and at most three before: thousands in one country, thousandths in another
    [GeneratedRegex(@"^([1-9][0-9]{0,2})([.,])([0-9]{3})$", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex OneMark { get; }

    [GeneratedRegex(@"^0[.,][0-9]{1,12}$", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Nought { get; }

    [GeneratedRegex(@"[0-9]{4}-[0-9]{1,2}-[0-9]{1,2}|[0-9]{1,2}-[0-9]{1,2}-[0-9]{4}", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex DateWithHyphens { get; }

    // A mark with one or two digits behind it can only be a decimal mark
    [GeneratedRegex(@"(?<![0-9.,])[0-9]+(?:[ \u00A0\u202F.'][0-9]{3}){0,6},[0-9]{1,2}(?![0-9]|[.,][0-9])", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex CommaDecimal { get; }

    [GeneratedRegex(@"(?<![0-9.,])[0-9]+(?:[ \u00A0\u202F,'][0-9]{3}){0,6}\.[0-9]{1,2}(?![0-9]|[.,/-][0-9])", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex PointDecimal { get; }

    [GeneratedRegex(@"(?<![0-9./-])([0-9]{1,2})([./-])([0-9]{1,2})\2(?:[0-9]{4}|[0-9]{2})(?![0-9]|[./-][0-9])", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex DateInFigures { get; }

    [GeneratedRegex(@"(?:\bfrom|\bstarting\s+(?:at|from)|\bas\s+low\s+as|\bapprox(?:\.|imately)?|\babout|\baround|\bcirca|\bestimated(?:\s+at)?|\bup\s+to|~)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Loosely { get; }

    [GeneratedRegex(@"^\s*(?:[-\u2010-\u2014\u2212]|to)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Between { get; }

    private static bool IsGap(char c) => c is ' ' or '\u00A0' or '\u202F';

    private static bool IsSign(char c) => c is '\u20AC' or '$' or '\u00A3' or '\u00A5';

    private static string Capped(string line) => line.Length > LongestLine ? line[..LongestLine] : line;

    /// <summary>How the offer writes decimals, when at least two of its amounts show it and none shows the opposite.</summary>
    public static Marks MarksOf(string text) => WritingOf(text.Split('\n')).Marks;

    /// <summary>How an offer writes its numbers and dates. Each line is looked at once.</summary>
    /// <param name="lines">The paragraphs of the offer.</param>
    public static Writing WritingOf(IEnumerable<string> lines)
    {
        var (commas, points, dayFirst, monthFirst, hasGapGroups) = (0, 0, 0, 0, false);
        var dollars = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            foreach (var whole in lines)
            {
                var line = Capped(whole);
                commas += CommaDecimal.Matches(line).Count(m => SaysHowDecimalsAreWritten(line, m));
                points += PointDecimal.Matches(line).Count(m => SaysHowDecimalsAreWritten(line, m));

                foreach (Match date in DateInFigures.Matches(line))
                {
                    var (a, b) = (int.Parse(date.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture), int.Parse(date.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture));
                    dayFirst += a is > 12 and <= 31 && b is >= 1 and <= 12 ? 1 : 0;
                    monthFirst += b is > 12 and <= 31 && a is >= 1 and <= 12 ? 1 : 0;
                }

                hasGapGroups |= Token.Matches(line).Any(m => m.Value.Split(' ', '\u00A0', '\u202F') is { Length: > 1 } groups && groups.Skip(1).Any(g => g[0] == '0'));
                dollars.UnionWith(Named(line).Where(c => c is "USD" or "AUD" or "CAD"));
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // A text that takes too long to look through settles nothing, and a number with two readings stays one
            return Writing.Unknown;
        }

        return new Writing(commas >= 2 && points == 0 ? Marks.Comma : points >= 2 && commas == 0 ? Marks.Point : Marks.Unknown, hasGapGroups, dollars.Count == 1 ? dollars.First() : null,
            dayFirst > 0 && monthFirst == 0 ? true : monthFirst > 0 && dayFirst == 0 ? false : null);
    }

    /// <summary>Only an amount says how decimals are written: a number with a currency or a per cent sign beside it, or with exactly two decimals. The number of a clause ("1.2 Prices"), which begins its
    /// paragraph, and "USB 3.2" say nothing about it.</summary>
    private static bool SaysHowDecimalsAreWritten(string line, Match match)
    {
        if (line.AsSpan(0, match.Index).Trim().Length == 0)
        {
            return false;
        }

        var end = match.Index + match.Length;
        var decimals = match.Length - 1 - match.Value.LastIndexOfAny(['.', ',']);
        return decimals == 2 || CurrencyAt(line, new Number(match.Index, end, [], [])) != null || (end < line.Length && line[end] == '%') || (end + 1 < line.Length && IsGap(line[end]) && line[end + 1] == '%');
    }

    /// <summary>The values a written number can have. Empty for what is no single number ("4.2.7", "31.03.2026").</summary>
    /// <param name="marks">How the document it stands in writes decimals. It settles "1.200" and "1,200"; without it both readings come back, the thousands first.</param>
    public static IReadOnlyList<decimal> Readings(string written, Marks marks = Marks.Unknown)
    {
        var compact = string.Concat(written.Where(c => !IsGap(c))).Replace('\u2019', '\'');

        if (compact.Count(c => c is >= '0' and <= '9') > MostDigits || compact.Any(c => c is not (>= '0' and <= '9' or '.' or ',' or '\'')))
        {
            return [];
        }

        // A nought before the mark makes it a decimal mark: "0,125" is an eighth
        if (Nought.IsMatch(compact))
        {
            return [decimal.Parse(compact.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)];
        }

        if (OneMark.Match(compact) is { Success: true } one)
        {
            var thousands = decimal.Parse(one.Groups[1].Value + one.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture);
            var thousandths = decimal.Parse($"{one.Groups[1].Value}.{one.Groups[3].Value}", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            var isDecimalMark = one.Groups[2].Value == "," ? marks == Marks.Comma : marks == Marks.Point;
            return marks == Marks.Unknown ? [thousands, thousandths] : isDecimalMark ? [thousandths] : [thousands];
        }

        // Everything else can be read in one way: Figures knows the groups of each country
        return Figures.Readings(compact) is [var only, ..] ? [only] : [];
    }

    /// <summary>A whole number that a person typed, such as how many units they buy, read as an offer's numbers are: "1,200" is 1200 or 1.2, so it is no answer, and the person is asked to write it plainly.</summary>
    /// <returns>Null when what was typed is not one whole number from 1 to the most.</returns>
    public static int? Whole(string written, int most) => Readings(written.Trim()) is [var only] && only == decimal.Truncate(only) && only >= 1m && only <= most ? (int)only : null;

    private static string Bare(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c) && !IsGap(c))).Replace('\u2019', '\'').ToLowerInvariant();

    private static readonly Dictionary<string, decimal> Times = new(StringComparer.Ordinal) { ["thousand"] = 1_000m, ["million"] = 1_000_000m, ["billion"] = 1_000_000_000m };

    private static string LettersBefore(string text, int at)
    {
        var from = at;

        while (from > 0 && char.IsLetter(text[from - 1]))
        {
            from--;
        }

        return text[from..at];
    }

    private static string LettersAt(string text, int at)
    {
        var to = at;

        while (to < text.Length && char.IsLetter(text[to]))
        {
            to++;
        }

        return text[at..to];
    }

    /// <summary>Where a number begins when the currency before it is counted in: "EUR 500", "€500". The place of the number itself when none stands there.</summary>
    private static int WithCurrencyBefore(string text, int start)
    {
        var at = start;

        if (at > 0 && IsGap(text[at - 1]))
        {
            at--;
        }

        if (at > 0 && IsSign(text[at - 1]))
        {
            return at - 1 - LettersBefore(text, at - 1).Length;
        }

        return LettersBefore(text, at) is { Length: > 0 } word && CurrencyWords.ContainsKey(word.ToLowerInvariant()) ? at - word.Length : start;
    }

    /// <summary>Every number of a text, in order, also those written in words ("two years"). What is part of a date, a time or a word ("A4", "v2", "3rd") is left out.</summary>
    public static IReadOnlyList<Number> In(string text, Writing? writing = null)
    {
        writing ??= Writing.Unknown;
        var found = new List<Number>();
        var read = Figures.Of(text, isQuote: true);
        var dates = DateWithHyphens.Matches(text).Select(m => (Start: m.Index, End: m.Index + m.Length)).Concat(read.DaySpans).ToList();

        foreach (Match match in Token.Matches(text))
        {
            var (start, end) = (match.Index, match.Index + match.Length);
            var before = start > 0 && char.IsLetter(text[start - 1]) ? LettersBefore(text, start) : "";

            // "EUR1,089.00" is an amount. "K14" and "v2" are names
            if ((before.Length > 0 && !(before.Length == 3 && CurrencyWords.ContainsKey(before.ToLowerInvariant()))) || IsJoined(text, start, end) || dates.Any(d => start >= d.Start && end <= d.End))
            {
                continue;
            }

            var after = LettersAt(text, end);

            if (after.ToLowerInvariant() is "st" or "nd" or "rd" or "th")
            {
                continue;
            }

            found.Add(ReadOne(text, match.Value, start, end, after, writing));
        }

        foreach (var (start, end, value) in read.Worded)
        {
            // "One" is a number only before a stretch of time: "one year", and not "one of them" or "one-off"
            var isCounted = value != 1m || (Following.Match(text[end..Math.Min(text.Length, end + 40)]) is { Success: true } next && Time.ContainsKey(Singular(next.Groups[2].Value.ToLowerInvariant())));

            if (isCounted && !dates.Any(d => start >= d.Start && end <= d.End) && !found.Any(n => start < n.End && n.Start < end))
            {
                found.Add(new Number(start, end, [value], [Bare(text[start..end])], IsWord: true));
            }
        }

        found.Sort((a, b) => a.Start.CompareTo(b.Start));

        // "10-12 days", "EUR 900 to 1,100": two ends of one range
        for (var i = 0; i + 1 < found.Count; i++)
        {
            var (left, right) = (found[i], found[i + 1]);

            if (!left.IsWord && !right.IsWord && left.Pair < 0 && Between.IsMatch(text[left.End..WithCurrencyBefore(text, right.Start)]))
            {
                found[i] = left with { Pair = i + 1 };
                found[i + 1] = right with { Pair = i, Readings = [.. right.Readings.Select(Math.Abs)] };
            }
        }

        return found;
    }

    private static Number ReadOne(string text, string written, int start, int end, string after, Writing writing)
    {
        var groups = written.Split(' ', '\u00A0', '\u202F');
        var (doubt, thousands) = (Doubt.None, (decimal?)null);
        var forms = new List<string> { Bare(written) };
        var readings = new List<decimal>(Readings(written, writing.Marks));

        if (readings.Count > 1)
        {
            doubt = Doubt.Mark;
        }

        if (OneMark.IsMatch(Bare(written)))
        {
            thousands = Readings(written)[0];
        }

        // Digits of another script beside it ("1.٢٠٠"): the number goes on in figures that the code does not read, so what it did read is not the number
        static bool IsOther(char c) => char.IsDigit(c) && c is not (>= '0' and <= '9');
        var goesOn = (end < text.Length && IsOther(text[end])) || (end + 1 < text.Length && text[end] is '.' or ',' && IsOther(text[end + 1])) || (start > 0 && IsOther(text[start - 1]))
                     || (start > 1 && text[start - 1] is '.' or ',' && IsOther(text[start - 2]));

        // More groups follow than a number has, or it has more digits than an amount
        if (goesOn || readings.Count == 0 || (end + 3 < text.Length && IsGap(text[end]) && char.IsDigit(text[end + 1]) && char.IsDigit(text[end + 2]) && char.IsDigit(text[end + 3]) && groups.Length > 6))
        {
            return new Number(start, end, [], forms, Doubt.Unreadable);
        }

        // A gap may group thousands or divide two numbers. A group that begins with a nought ("10 000") can only be part of a number, and so can any group in an offer that writes such numbers elsewhere
        if (groups.Length > 1 && !writing.GroupsWithGaps && !groups.Skip(1).Any(g => g[0] == '0'))
        {
            doubt = Doubt.Gap;

            for (var from = 1; from < groups.Length; from++)
            {
                var tail = string.Join(" ", groups.Skip(from));
                forms.Add(Bare(tail));
                readings.AddRange(Readings(tail, writing.Marks).Where(r => !readings.Contains(r)));
            }
        }

        // "45k", "EUR 1.2m", "1.2 million". An "m" is a million only beside a currency: "5m" of cable is five metres
        var (times, endWith) = (1m, end);
        var hasCurrency = WithCurrencyBefore(text, start) < start;

        if (after.Length > 0)
        {
            var letters = after.ToLowerInvariant();
            var hasCurrencyAfter = CurrencyAt(text, new Number(start, end + after.Length, [], [])) != null;

            if (letters == "k")
            {
                (times, endWith) = (1_000m, end + 1);
            }
            else if (letters is "m" or "mn" or "bn")
            {
                if (!hasCurrency && !hasCurrencyAfter)
                {
                    return new Number(start, end, [], forms, Doubt.Unreadable);
                }

                (times, endWith) = (letters == "bn" ? 1_000_000_000m : 1_000_000m, end + after.Length);
            }
        }
        else if (end < text.Length && IsGap(text[end]) && Times.TryGetValue(LettersAt(text, end + 1).ToLowerInvariant(), out var word))
        {
            (times, endWith) = (word, end + 1 + LettersAt(text, end + 1).Length);
        }

        if (IsNegative(text, start, end, written))
        {
            times = -times;
        }

        var isLoose = Loosely.IsMatch(text[Math.Max(0, WithCurrencyBefore(text, start) - 24)..WithCurrencyBefore(text, start)]);
        return new Number(start, endWith, times == 1m ? readings : [.. readings.Select(r => r * times)], forms, doubt, thousands * times, IsLoose: isLoose);
    }

    /// <summary>A minus before the number or before its currency ("-500", "-€500", "-EUR 500.00"), a dash after it ("500,00-"), or brackets around an amount ("(500.00)").</summary>
    private static bool IsNegative(string text, int start, int end, string written)
    {
        static bool IsMinus(char c) => c is '-' or '\u2212';
        var from = WithCurrencyBefore(text, start);

        // A dash with a digit or a letter before it joins two things ("10-12", "K14-2") and is no minus
        if (from > 0 && IsMinus(text[from - 1]) && (from == 1 || !char.IsLetterOrDigit(text[from - 2])) && !(text[..(from - 1)].TrimEnd() is { Length: > 0 } left && char.IsDigit(left[^1])))
        {
            return true;
        }

        if (end < text.Length && IsMinus(text[end]) && (end + 1 == text.Length || !char.IsLetterOrDigit(text[end + 1])))
        {
            return true;
        }

        var after = end;

        while (after < text.Length && (IsGap(text[after]) || IsSign(text[after]) || char.IsLetter(text[after])) && after - end <= 5)
        {
            after++;
        }

        return from > 0 && text[from - 1] == '(' && after < text.Length && text[after] == ')' && (written.Contains('.') || written.Contains(',') || from < start);
    }

    // "31/03" and "14:00": a mark with a digit on both sides ties this number to the next, and the two are no amount
    private static bool IsJoined(string text, int start, int end) =>
        (end + 1 < text.Length && text[end] is '/' or ':' && char.IsDigit(text[end + 1])) || (start > 1 && text[start - 1] is '/' or ':' && char.IsDigit(text[start - 2]));

    /// <summary>The numbers of a list that a model's figure names: those written exactly as it writes it, gaps aside, or, when there is none, those with its value ("1049.00" for "1.049,00", "2" for "two").
    /// Empty when the text has no such number: a part of a longer one does not count.</summary>
    public static IReadOnlyList<Number> Named(IReadOnlyList<Number> numbers, string written, Writing? writing = null)
    {
        var wanted = Token.Match(written) is { Success: true } token ? Bare(token.Value) : Bare(written);

        if (wanted.Length == 0)
        {
            return [];
        }

        if (numbers.Where(n => n.Forms.Contains(wanted)).ToList() is { Count: > 0 } byForm)
        {
            return byForm;
        }

        var values = In(written, writing).FirstOrDefault()?.Readings ?? [];
        return [.. numbers.Where(n => n.Readings.Any(values.Contains))];
    }

    /// <summary>The first number of a text that a model's figure names. Null when the text has no such number.</summary>
    public static Number? Find(string text, string written, Writing? writing = null) => Named(In(text, writing), written, writing).FirstOrDefault();

    /// <summary>A dollar sign whose country nothing says.</summary>
    public const string AnyDollar = "$";

    /// <summary>A currency sign with letters before it that the code does not know ("NZ$", "HK$"). Nothing is converted from it.</summary>
    public const string NoCurrency = "?";

    private static readonly Dictionary<string, string> CurrencyWords = new(StringComparer.Ordinal)
    {
        ["eur"] = "EUR", ["euro"] = "EUR", ["euros"] = "EUR", ["usd"] = "USD", ["dollar"] = AnyDollar, ["dollars"] = AnyDollar, ["gbp"] = "GBP", ["pound"] = "GBP", ["pounds"] = "GBP", ["sek"] = "SEK", ["nok"] = "NOK",
        ["dkk"] = "DKK", ["chf"] = "CHF", ["pln"] = "PLN", ["czk"] = "CZK", ["jpy"] = "JPY", ["yen"] = "JPY", ["cad"] = "CAD", ["aud"] = "AUD",
    };

    // The letters that say which dollar a "$" is
    private static readonly Dictionary<string, string> DollarOf = new(StringComparer.Ordinal)
    {
        [""] = AnyDollar, ["US"] = "USD", ["USD"] = "USD", ["A"] = "AUD", ["AU"] = "AUD", ["AUD"] = "AUD", ["C"] = "CAD", ["CA"] = "CAD", ["CAD"] = "CAD", ["CDN"] = "CAD",
    };

    [GeneratedRegex(@"\b(US|U\.S\.|American|Australian|Canadian)\s+dollars?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex DollarPhrase { get; }

    private static string DollarOfPhrase(string country) => char.ToUpperInvariant(country[0]) switch { 'A' when country.StartsWith("Au", StringComparison.OrdinalIgnoreCase) => "AUD", 'C' => "CAD", _ => "USD" };

    /// <summary>What a currency sign stands for, with the letters that stand before it: "A$" is Australian, "$" by itself is some dollar, and "NZ$" is one that the code does not know.</summary>
    private static string Signed(char sign, string letters) => sign switch
    {
        '\u20AC' => "EUR",
        '\u00A3' => "GBP",
        '\u00A5' => letters.ToUpperInvariant() is "CN" or "CNY" or "RMB" ? NoCurrency : "JPY",
        _ => DollarOf.TryGetValue(letters.ToUpperInvariant(), out var dollar) ? dollar : NoCurrency,
    };

    /// <summary>The currency written directly beside a number: a sign or a word before it ("€ 1,149", "EUR 1,149", "A$ 1,149") or after it ("1 149,00 €", "1,149 euros", "1,149 US dollars").
    /// <see cref="AnyDollar"/> for a dollar whose country the place does not say, <see cref="NoCurrency"/> for a sign with letters that the code does not know, and null when no currency stands there.</summary>
    public static string? CurrencyAt(string text, Number number)
    {
        var at = number.Start;

        while (at > 0 && (IsGap(text[at - 1]) || text[at - 1] is '-' or '\u2212' or '(') && number.Start - at < 3)
        {
            at--;
        }

        if (at > 0 && IsSign(text[at - 1]))
        {
            var sign = text[at - 1];
            var letters = LettersBefore(text, at - 1);

            // "CAD $1,000": the code stands before the sign with a gap
            if (letters.Length == 0 && at >= 2 && IsGap(text[at - 2]) && LettersBefore(text, at - 2) is { Length: 3 } code && code.All(char.IsUpper))
            {
                return CurrencyWords.TryGetValue(code.ToLowerInvariant(), out var named) && named != AnyDollar ? named : NoCurrency;
            }

            return Signed(sign, letters);
        }

        if (LettersBefore(text, at) is { Length: > 0 } word && CurrencyWords.TryGetValue(word.ToLowerInvariant(), out var front))
        {
            return front;
        }

        var after = number.End;

        while (after < text.Length && IsGap(text[after]) && after - number.End < 2)
        {
            after++;
        }

        if (after >= text.Length)
        {
            return null;
        }

        // "40 €1,089.00": a sign that a digit follows directly belongs to that number
        if (IsSign(text[after]))
        {
            return after + 1 < text.Length && char.IsDigit(text[after + 1]) ? null : Signed(text[after], "");
        }

        if (DollarPhrase.Match(text, after, Math.Min(24, text.Length - after)) is { Success: true } phrase && phrase.Index == after)
        {
            return DollarOfPhrase(phrase.Groups[1].Value);
        }

        return CurrencyWords.TryGetValue(LettersAt(text, after).ToLowerInvariant(), out var back) ? back : null;
    }

    [GeneratedRegex(@"[\u20AC$\u00A3\u00A5]|\p{L}+", RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Wordlike { get; }

    /// <summary>Every currency that a text names, by sign, code or word.</summary>
    private static IEnumerable<string> Named(string text)
    {
        foreach (Match phrase in DollarPhrase.Matches(text))
        {
            yield return DollarOfPhrase(phrase.Groups[1].Value);
        }

        foreach (Match word in Wordlike.Matches(text))
        {
            if (IsSign(word.Value[0]))
            {
                yield return Signed(word.Value[0], LettersBefore(text, word.Index));
            }
            else if (CurrencyWords.TryGetValue(word.Value.ToLowerInvariant(), out var named))
            {
                yield return named;
            }
        }
    }

    /// <summary>The one currency that a text names, when it names exactly one: the heading "All prices in EUR" settles the rows under it. A "$" beside one named kind of dollar is that kind.</summary>
    public static string? CurrencyIn(string text)
    {
        var named = Named(Capped(text)).Distinct(StringComparer.Ordinal).ToList();

        if (named.Contains(AnyDollar) && named.Count(c => c is "USD" or "AUD" or "CAD") == 1)
        {
            named.Remove(AnyDollar);
        }

        return named is [var only] ? only : null;
    }

    /// <summary>The currency that a requirement's unit names ("EUR", "€", "euros"), or null when the unit is none.</summary>
    public static string? CurrencyOf(string unit) =>
        unit.Trim() is { Length: > 0 } word && (word.Length == 1 && IsSign(word[0]) ? Signed(word[0], "") : CurrencyWords.GetValueOrDefault(word.ToLowerInvariant())) is { } named && named != AnyDollar ? named : null;

    // The unit after a number, past a bracket that says the number again: "30 (thirty) days", "thirty (30) days". A unit may have a mark in it: "km/h", "°C"
    [GeneratedRegex(@"^[\s\u00A0\u202F-]*(?:\([^()]{1,24}\)|\))?[\s\u00A0\u202F-]*((?:working|business|calendar)[\s-]+)?(\p{L}+(?:/\p{L}+)?|°\p{L}|%)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Following { get; }

    [GeneratedRegex(@"^\s*((?:working|business|calendar)[\s-]+)?(.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTime)]
    private static partial Regex Wanted { get; }

    // How long each unit of time is, in hours and in months. A day is not a fixed part of a month, so the two families meet at 365 days a year: a year is 12 months and 365 days, whichever way it is counted
    private static readonly Dictionary<string, (decimal Hours, decimal Months)> Time = new(StringComparer.Ordinal)
    {
        ["hour"] = (1m, 0m), ["hr"] = (1m, 0m), ["day"] = (24m, 0m), ["week"] = (168m, 0m), ["wk"] = (168m, 0m), ["month"] = (0m, 1m), ["mth"] = (0m, 1m), ["year"] = (0m, 12m), ["yr"] = (0m, 12m),
    };

    private const decimal HoursInAYear = 365m * 24m;

    // Units that the code knows as units, so that "2 years" and "24 months" are not compared as 2 and 24 when the requirement names no unit
    private static readonly HashSet<string> Measures = new(StringComparer.Ordinal)
    {
        "%", "gb", "mb", "tb", "kb", "kg", "g", "km", "m", "cm", "mm", "l", "w", "kw", "kwh", "wh", "mah", "hz", "mhz", "ghz", "inch", "minute", "min", "second", "sec", "piece", "pc", "unit", "user", "seat",
    };

    private static string Singular(string word) => word is "percent" or "pct" ? "%" : word.Length > 2 && word.EndsWith('s') ? word[..^1] : word;

    /// <summary>The unit that stands after a number: "36 months" is "month", "two-year" is "year", "5 per cent" is "%". With whether the days or hours are working ones.</summary>
    private static (string Word, bool IsWorking)? UnitAfter(string text, Number number)
    {
        var rest = text[number.End..Math.Min(text.Length, number.End + 40)];

        if (Following.Match(rest) is not { Success: true } next)
        {
            return null;
        }

        var word = Singular(next.Groups[2].Value.ToLowerInvariant());

        // "5 per cent"
        if (word == "per" && rest[(next.Index + next.Length)..].TrimStart().StartsWith("cent", StringComparison.OrdinalIgnoreCase))
        {
            word = "%";
        }

        return (word, next.Groups[1].Value.StartsWith("working", StringComparison.OrdinalIgnoreCase) || next.Groups[1].Value.StartsWith("business", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The value of a number in the unit that a requirement counts in, with the arithmetic when the offer counts in another.</summary>
    /// <param name="unit">What the requirement counts: "days", "working days", "months", "GB". Empty for a number without a unit, which is taken as it is, with the unit that the offer gives it.</param>
    /// <returns>Null when the word after the number is not the unit and can't be converted to it. Then nothing is proven.</returns>
    public static Measured? InUnit(string text, Number number, decimal reading, string unit)
    {
        var after = UnitAfter(text, number);

        if (unit.Trim().Length == 0)
        {
            var known = after is { } own && (Time.ContainsKey(own.Word) || Measures.Contains(own.Word)) ? $"{(own.IsWorking ? "working " : "")}{own.Word}" : "";
            return new Measured(reading, "", known);
        }

        if (after is not { } stands || Wanted.Match(unit.ToLowerInvariant()) is not { Success: true } asked)
        {
            return null;
        }

        var (written, isWorking) = stands;

        var wanted = Singular(asked.Groups[2].Value.Trim());
        var wantsWorking = asked.Groups[1].Value.StartsWith("working", StringComparison.Ordinal) || asked.Groups[1].Value.StartsWith("business", StringComparison.Ordinal);

        if (written == wanted && isWorking == wantsWorking)
        {
            return new Measured(reading, "", wanted);
        }

        if (!Time.TryGetValue(written, out var from) || !Time.TryGetValue(wanted, out var to))
        {
            return null;
        }

        // Working time is known for days only: five working days are a week of seven. How long a working hour is, nobody says
        if ((isWorking && written != "day") || (wantsWorking && wanted != "day"))
        {
            return null;
        }

        var (value, steps) = (reading, new List<string>());

        if (isWorking)
        {
            value = value * 7m / 5m;
            steps.Add("× 7 ÷ 5 (working days to calendar days)");
        }

        if (from != to)
        {
            // Within hours, days and weeks, or within months and years, the conversion is exact. Between them a year is 365 days and a month a twelfth of it, so 12 months and 1 year are the same number of days
            var hours = from.Hours > 0m ? value * from.Hours : value * from.Months * HoursInAYear / 12m;
            value = to.Months > 0m && from.Months > 0m ? value * from.Months / to.Months : to.Hours > 0m ? hours / to.Hours : hours * 12m / HoursInAYear / to.Months;
            steps.Add(from.Months > 0m == to.Months > 0m ? $"{written}s to {wanted}s" : $"{written}s to {wanted}s at 365 days a year, 12 months a year");
        }

        if (wantsWorking)
        {
            value = value * 5m / 7m;
            steps.Add("× 5 ÷ 7 (calendar days to working days)");
        }

        value = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        var name = $"{(wantsWorking ? "working " : "")}{wanted}s";
        return new Measured(value, steps.Count == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"{reading:0.##} {(isWorking ? "working " : "")}{written}s {string.Join(", ", steps)} = {value:0.##} {name}"), name);
    }
}
