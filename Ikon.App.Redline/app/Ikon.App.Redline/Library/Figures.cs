/// <summary>What a number counts, when the text says so with a sign or a word that the code knows.</summary>
public enum Measure
{
    None,
    Percent,
    Euro,
    Dollar,
    Pound,
    Yen,
    Franc,
    Krona,
    Krone,
    Hour,
    Day,
    Week,
    Month,
    Year,
}

/// <summary>A number as a text gives it.</summary>
/// <param name="Values">Every value it may have. A sentence's number has one, the likeliest.</param>
/// <param name="IsOne">The word "one" by itself, which "a" or "each" in a clause confirms.</param>
public sealed record Figure(IReadOnlyList<decimal> Values, Measure Unit, bool IsOne);

/// <summary>A date as a text gives it: in figures ("31.03.2026"), or with the month as a word and whatever of day and year stands beside it.</summary>
/// <param name="Readings">Each day, month and year it may mean. Day or year is 0 when the text does not give it.</param>
/// <param name="Written">For a date in figures, its three numbers in the order they are written.</param>
/// <param name="IsYearFirst">A date in figures that begins with the year, which can be read one way only.</param>
public sealed record Day(IReadOnlyList<(int Day, int Month, int Year)> Readings, (int, int, int)? Written = null, bool IsYearFirst = false);

/// <summary>Everything in a text that the check compares.</summary>
/// <param name="Whole">Numbers that can't be read as one value, such as "4.2.7", "1/2" and "14:00". They are compared as they are written.</param>
/// <param name="Ones">For each "a", "an", "each", "every", "per", "single" or "once": the unit after it.</param>
/// <param name="Weekdays">0 is Monday.</param>
/// <param name="Spans">Where each number or date stands, with its sign, its unit and a word such as "million". A number of whose words one changed counts as changed whole.</param>
/// <param name="Taken">Where the words begin that were read as a number, a unit, a month or a weekday. They are no names.</param>
/// <param name="Placed">Each number with where it stands and the values it may have. A date stands here with its day and its year.</param>
public sealed record Read(List<Figure> Figures, List<string> Whole, List<Measure> Ones, List<Day> Days, HashSet<int> Weekdays, List<(int Start, int End)> Spans, HashSet<int> Taken, List<(int Start, int End, IReadOnlyList<decimal> Values)> Placed);

/// <summary>The numbers, dates and names of a sentence, and whether the words of a clause confirm them. It knows English: its number words, months and weekdays.</summary>
public static partial class Figures
{
    private static readonly string[] Months = ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];
    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    // Cut short, these are dates only with a capital letter: "Mar" and "Sun", not "mar" and "sun"
    private static readonly Dictionary<string, int> ShortMonths = new(StringComparer.Ordinal)
    {
        ["jan"] = 1, ["feb"] = 2, ["mar"] = 3, ["apr"] = 4, ["jun"] = 6, ["jul"] = 7, ["aug"] = 8, ["sep"] = 9, ["sept"] = 9, ["oct"] = 10, ["nov"] = 11, ["dec"] = 12,
    };

    private static readonly Dictionary<string, int> ShortWeekdays = new(StringComparer.Ordinal)
    {
        ["mon"] = 0, ["tue"] = 1, ["tues"] = 1, ["wed"] = 2, ["weds"] = 2, ["thu"] = 3, ["thur"] = 3, ["thurs"] = 3, ["fri"] = 4, ["sat"] = 5, ["sun"] = 6,
    };

    private static readonly Dictionary<string, int> Small = new(StringComparer.Ordinal)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12,
        ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50,
        ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    // "The third day" is day 3, and "a third" is not "a tenth"
    private static readonly Dictionary<string, int> Ordinals = new(StringComparer.Ordinal)
    {
        ["first"] = 1, ["second"] = 2, ["third"] = 3, ["fourth"] = 4, ["fifth"] = 5, ["sixth"] = 6, ["seventh"] = 7, ["eighth"] = 8, ["ninth"] = 9, ["tenth"] = 10, ["eleventh"] = 11, ["twelfth"] = 12,
        ["thirteenth"] = 13, ["fourteenth"] = 14, ["fifteenth"] = 15, ["sixteenth"] = 16, ["seventeenth"] = 17, ["eighteenth"] = 18, ["nineteenth"] = 19, ["twentieth"] = 20, ["thirtieth"] = 30, ["fortieth"] = 40,
        ["fiftieth"] = 50, ["sixtieth"] = 60, ["seventieth"] = 70, ["eightieth"] = 80, ["ninetieth"] = 90, ["hundredth"] = 100, ["thousandth"] = 1000,
        ["thirds"] = 3, ["fourths"] = 4, ["fifths"] = 5, ["sixths"] = 6, ["sevenths"] = 7, ["eighths"] = 8, ["ninths"] = 9, ["tenths"] = 10, ["hundredths"] = 100, ["thousandths"] = 1000,
    };

    private static readonly Dictionary<string, decimal> Large = new(StringComparer.Ordinal) { ["hundred"] = 100, ["thousand"] = 1000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000 };

    // In a clause, each of these words counts as "one"
    private static readonly HashSet<string> Single = new(StringComparer.Ordinal) { "a", "an", "single", "each", "every", "per", "once" };

    private static readonly Dictionary<string, Measure> UnitWords = new(StringComparer.Ordinal)
    {
        ["percent"] = Measure.Percent, ["euro"] = Measure.Euro, ["euros"] = Measure.Euro, ["eur"] = Measure.Euro, ["dollar"] = Measure.Dollar, ["dollars"] = Measure.Dollar, ["usd"] = Measure.Dollar,
        ["pound"] = Measure.Pound, ["pounds"] = Measure.Pound, ["gbp"] = Measure.Pound, ["yen"] = Measure.Yen, ["jpy"] = Measure.Yen, ["franc"] = Measure.Franc, ["francs"] = Measure.Franc, ["chf"] = Measure.Franc,
        ["krona"] = Measure.Krona, ["kronor"] = Measure.Krona, ["sek"] = Measure.Krona, ["krone"] = Measure.Krone, ["kroner"] = Measure.Krone, ["nok"] = Measure.Krone, ["dkk"] = Measure.Krone,
        ["hour"] = Measure.Hour, ["hours"] = Measure.Hour, ["day"] = Measure.Day, ["days"] = Measure.Day, ["week"] = Measure.Week, ["weeks"] = Measure.Week, ["month"] = Measure.Month, ["months"] = Measure.Month,
        ["year"] = Measure.Year, ["years"] = Measure.Year,
    };

    // "30 calendar days", "ten business days": the word between the number and what it counts
    private static readonly HashSet<string> KindsOfTime = new(StringComparer.Ordinal) { "calendar", "business", "working", "consecutive", "full", "whole", "clear", "further", "more", "additional" };

    // Words that begin a sentence with a capital letter and name nobody. Any other first word is checked as a name is
    private static readonly HashSet<string> Openers = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "this", "that", "these", "those", "it", "its", "they", "their", "them", "there", "here", "he", "she", "his", "her", "we", "our", "you", "your", "yours", "my", "if", "when", "where",
        "while", "once", "after", "before", "until", "unless", "although", "though", "because", "since", "as", "so", "but", "and", "or", "nor", "yet", "for", "in", "on", "at", "by", "to", "from", "with", "without",
        "within", "under", "over", "during", "between", "among", "against", "about", "above", "below", "per", "upon", "into", "out", "up", "no", "not", "none", "nothing", "nobody", "any", "anyone", "anybody",
        "anything", "all", "both", "each", "every", "either", "neither", "some", "someone", "somebody", "something", "such", "other", "another", "most", "more", "many", "much", "few", "fewer", "several", "only",
        "also", "however", "otherwise", "then", "thus", "therefore", "instead", "yes", "what", "who", "whom", "whose", "which", "why", "how", "is", "are", "was", "were", "be", "been", "being", "do", "does", "did",
        "has", "have", "had", "can", "could", "might", "must", "shall", "should", "will", "would", "everyone", "everybody", "everything", "whoever", "whatever", "whenever", "wherever", "half", "twice", "double",

        // What an explanation of a change begins with, and names nobody
        "now", "previously", "formerly", "earlier", "later", "still", "already", "just", "even", "less", "least", "new", "old", "same", "different", "small", "minor", "late", "early", "longer", "shorter", "higher",
        "lower", "change", "changes", "clause", "clauses", "wording", "word", "words", "version", "text", "sentence", "paragraph", "heading", "list", "item", "items", "rule", "rules", "right", "rights", "duty", "duties",
        "obligation", "obligations", "limit", "limits", "cap", "deadline", "deadlines", "period", "term", "terms", "time", "date", "dates", "amount", "amounts", "sum", "cost", "costs", "fee", "fees", "price", "prices",
        "payment", "payments", "interest", "notice", "delivery", "deliveries", "termination", "renewal", "liability", "damages", "warranty", "formatting", "punctuation", "spelling", "failing", "ending", "paying",
        "giving", "either", "whichever", "people", "anyone",
    };

    private enum Kind
    {
        Word,
        Number,
        Sign,
    }

    private readonly record struct Token(Kind Kind, int Start, int End);

    /// <summary>What the scan found, in order, before the dates are put together.</summary>
    private sealed class Item
    {
        public int Start;
        public int End;
        public IReadOnlyList<decimal>? Values;
        public Measure Unit;
        public bool IsOne;
        public bool IsPlain;
        public bool IsYear;
        public int Month;
        public bool IsWord;
        public bool IsUsed;
    }

    // No number is written longer than this. What is longer is compared as it is written
    private const int LongestNumber = 40;

    [GeneratedRegex(@"^(\d{1,4})([./-])(\d{1,2})\2(\d{1,4})$")]
    private static partial Regex DateInFigures { get; }

    [GeneratedRegex(@"^\d{1,2}:\d{2}(:\d{2})?$")]
    private static partial Regex Time { get; }

    [GeneratedRegex(@"^\d{1,3}(,\d{3})+(\.\d+)?$")]
    private static partial Regex CommaGroups { get; }

    [GeneratedRegex(@"^\d{1,3}(\.\d{3})+(,\d+)?$")]
    private static partial Regex DotGroups { get; }

    [GeneratedRegex(@"^\d{1,3}('\d{3})+([.,]\d+)?$")]
    private static partial Regex TickGroups { get; }

    [GeneratedRegex(@"^\d+\.\d+$")]
    private static partial Regex DotDecimal { get; }

    [GeneratedRegex(@"^\d+[.,]\d+$")]
    private static partial Regex Decimal { get; }

    [GeneratedRegex(@"^\d+$")]
    private static partial Regex Digits { get; }

    private static bool IsGap(char c) => c is ' ' or '\u00A0' or '\u202F';

    /// <summary>The ways a written number can be read. "1.200" is 1.2 in one country and 1200 in another. "3,4" is read as a decimal only.</summary>
    /// <returns>The likeliest reading first. Empty for what is no single number, such as "4.2.7".</returns>
    public static IReadOnlyList<decimal> Readings(string number)
    {
        var compact = string.Concat(number.Where(c => !IsGap(c)));
        var readings = new List<decimal>();

        if (compact.Length > LongestNumber)
        {
            return readings;
        }

        void Add(string text)
        {
            if (decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) && !readings.Contains(value))
            {
                readings.Add(value);
            }
        }

        if (CommaGroups.IsMatch(compact))
        {
            Add(compact.Replace(",", ""));
        }
        else if (DotGroups.IsMatch(compact))
        {
            // One dot may be a decimal point, so "1.200" is read both ways. The decimal comes first, as an English text means it
            if (DotDecimal.IsMatch(compact))
            {
                Add(compact);
            }

            Add(compact.Replace(".", "").Replace(',', '.'));
        }
        else if (TickGroups.IsMatch(compact))
        {
            Add(compact.Replace("'", "").Replace(',', '.'));
        }
        else if (Decimal.IsMatch(compact))
        {
            Add(compact.Replace(',', '.'));
        }
        else if (Digits.IsMatch(compact))
        {
            Add(compact);
        }

        return readings;
    }

    private static List<Token> Scan(string text)
    {
        var tokens = new List<Token>();
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];

            if (char.IsLetter(c))
            {
                var j = i + 1;

                while (j < text.Length && (char.IsLetter(text[j]) || (text[j] is '\'' or '\u2019' && j + 1 < text.Length && char.IsLetter(text[j + 1]))))
                {
                    j++;
                }

                tokens.Add(new Token(Kind.Word, i, j));
                i = j;
            }
            else if (char.IsDigit(c))
            {
                var j = i;

                while (j < text.Length && char.IsDigit(text[j]))
                {
                    j++;
                }

                // "10 000": a gap and three digits, as often as it comes
                if (j - i <= 3)
                {
                    while (j + 3 < text.Length && IsGap(text[j]) && char.IsDigit(text[j + 1]) && char.IsDigit(text[j + 2]) && char.IsDigit(text[j + 3]) && (j + 4 >= text.Length || !char.IsDigit(text[j + 4])))
                    {
                        j += 4;
                    }
                }

                // A mark between two digits belongs to the number: "0.5", "1,200", "31/03/2026", "14:00", "10-12"
                while (j + 1 < text.Length && text[j] is '.' or ',' or '/' or ':' or '\'' or '-' && char.IsDigit(text[j + 1]))
                {
                    j++;

                    while (j < text.Length && char.IsDigit(text[j]))
                    {
                        j++;
                    }
                }

                tokens.Add(new Token(Kind.Number, i, j));
                i = j;
            }
            else
            {
                if (c is '%' or '\u20AC' or '$' or '\u00A3' or '\u00A5')
                {
                    tokens.Add(new Token(Kind.Sign, i, i + 1));
                }

                i++;
            }
        }

        return tokens;
    }

    private static bool IsCode(string text, Token token) => token.Kind == Kind.Word && text[token.Start..token.End] is "EUR" or "USD" or "GBP" or "CHF" or "SEK" or "NOK" or "DKK" or "JPY";

    /// <summary>How far a currency sign or code stands from the number on each side of it: 0 when they touch, 1 over a gap, -1 when no number is there. A code counts only over a gap.</summary>
    private static (int Before, int After) Beside(string text, List<Token> tokens, int index)
    {
        int Gap(int left, int right) => tokens[right].Start == tokens[left].End ? 0 : tokens[right].Start == tokens[left].End + 1 && IsGap(text[tokens[left].End]) ? 1 : -1;

        bool IsNumber(Token token) =>
            token.Kind == Kind.Number || (token.Kind == Kind.Word && text[token.Start..token.End].ToLowerInvariant() is var word && (Small.ContainsKey(word) || Large.ContainsKey(word) || word == "half"));

        var before = index > 0 && IsNumber(tokens[index - 1]) ? Gap(index - 1, index) : -1;
        var after = index + 1 < tokens.Count && tokens[index + 1].Kind == Kind.Number ? Gap(index, index + 1) : -1;
        return IsCode(text, tokens[index]) ? (before == 1 ? 1 : -1, after == 1 ? 1 : -1) : (before, after);
    }

    /// <summary>Where a text puts its currency signs, or its codes: counted over those that stand nearer to one number than to another.</summary>
    /// <returns>Above zero when more of them stand after their number, below zero when more stand before it.</returns>
    private static int SignsAfter(string text, bool codes)
    {
        var tokens = Scan(text);
        var after = 0;

        for (var i = 0; i < tokens.Count; i++)
        {
            if (codes ? IsCode(text, tokens[i]) : tokens[i].Kind == Kind.Sign && text[tokens[i].Start] != '%')
            {
                var (left, right) = Beside(text, tokens, i);
                after += left == right ? 0 : right < 0 || (left >= 0 && left < right) ? 1 : -1;
            }
        }

        return after;
    }

    private static Measure UnitOf(char sign) => sign switch
    {
        '%' => Measure.Percent,
        '\u20AC' => Measure.Euro,
        '$' => Measure.Dollar,
        '\u00A3' => Measure.Pound,
        '\u00A5' => Measure.Yen,
        _ => Measure.None,
    };

    /// <summary>Reads the numbers, dates and weekdays of a text.</summary>
    /// <param name="isClause">True for the words of a clause, which are read generously. A sentence about them is read strictly: only the likeliest reading of each number counts.</param>
    public static Read Of(string text, bool isClause)
    {
        var tokens = Scan(text);
        var read = new Read([], [], [], [], [], [], [], []);
        var items = new List<Item>();

        string Lower(Token token) => text[token.Start..token.End].ToLowerInvariant();

        // Two tokens belong together when only a gap stands between them, or a hyphen
        bool IsNext(int index, bool mayHyphen = false) =>
            index > 0 && index < tokens.Count && tokens[index].Start - tokens[index - 1].End == 1 && (IsGap(text[tokens[index - 1].End]) || (mayHyphen && text[tokens[index - 1].End] == '-'));

        bool IsNextWord(int index, bool mayHyphen = false) => IsNext(index, mayHyphen) && tokens[index].Kind == Kind.Word;

        // A currency sign or code belongs to the number it is written with: the one it touches, or the only one beside it. Between two numbers that stand equally near, the text's other amounts decide.
        // When they don't show it, the sign belongs to the number after it
        bool IsForNext(int index)
        {
            var (before, after) = Beside(text, tokens, index);

            if (before < 0 || after < 0 || before != after)
            {
                return after >= 0 && (before < 0 || after < before);
            }

            return SignsAfter(text, IsCode(text, tokens[index])) <= 0;
        }

        // After a number: "million", "and a half", and what it counts
        void Finish(Item item, ref int next, decimal[] values, bool mayGrow)
        {
            while (mayGrow && IsNextWord(next) && Large.TryGetValue(Lower(tokens[next]), out var times))
            {
                values = [.. values.Select(v => SafeTimes(v, times))];
                read.Taken.Add(tokens[next].Start);
                item.IsPlain = false;
                next++;
            }

            if (IsNextWord(next) && IsNextWord(next + 1) && IsNextWord(next + 2) && Lower(tokens[next]) == "and" && Lower(tokens[next + 1]) == "a" && Lower(tokens[next + 2]) == "half")
            {
                values = [.. values.Select(v => v + 0.5m)];
                read.Taken.Add(tokens[next + 2].Start);
                item.IsPlain = false;
                next += 3;
            }

            // "40 €1,089.00", "40 € 1,089.00": the sign is the next number's
            if (next < tokens.Count && tokens[next].Kind == Kind.Sign && tokens[next].Start - tokens[next - 1].End <= 1 && (tokens[next].Start == tokens[next - 1].End || IsGap(text[tokens[next - 1].End]))
                && (text[tokens[next].Start] == '%' || !IsForNext(next)))
            {
                item.Unit = UnitOf(text[tokens[next].Start]);
                next++;
            }
            else if (UnitAfter(next) is var (unit, after) && unit != Measure.None && !(IsCode(text, tokens[next]) && IsForNext(next)))
            {
                item.Unit = unit;

                for (var taken = next; taken < after; taken++)
                {
                    read.Taken.Add(tokens[taken].Start);
                }

                next = after;
            }
            else if (IsNextWord(next) && IsNextWord(next + 1) && Lower(tokens[next]) == "per" && Lower(tokens[next + 1]) == "cent")
            {
                item.Unit = Measure.Percent;
                next += 2;
            }

            item.Values = values;
            item.End = tokens[next - 1].End;
            item.IsPlain &= item.Unit == Measure.None;
        }

        // What a number counts, when the word for it follows: "30 days", "(30) days", "12-month", "ten business days"
        (Measure Unit, int Next) UnitAfter(int next)
        {
            bool Follows(int index) => index > 0 && index < tokens.Count && tokens[index].Kind == Kind.Word && text[tokens[index - 1].End..tokens[index].Start] is " " or "\u00A0" or "-" or ") " or ")";

            if (!Follows(next))
            {
                return (Measure.None, next);
            }

            if (UnitWords.TryGetValue(Lower(tokens[next]), out var unit))
            {
                return (unit, next + 1);
            }

            return KindsOfTime.Contains(Lower(tokens[next])) && IsNextWord(next + 1) && UnitWords.TryGetValue(Lower(tokens[next + 1]), out var time) && time >= Measure.Hour ? (time, next + 2) : (Measure.None, next);
        }

        var k = 0;

        while (k < tokens.Count)
        {
            var token = tokens[k];

            if (token.Kind == Kind.Sign)
            {
                k++;
                continue;
            }

            if (token.Kind == Kind.Number)
            {
                var (start, end, self) = (token.Start, token.End, k);

                // "3rd", "21st"
                if (end + 1 < text.Length && text[end..Math.Min(text.Length, end + 2)].ToLowerInvariant() is "st" or "nd" or "rd" or "th" && (end + 2 >= text.Length || !char.IsLetter(text[end + 2])))
                {
                    end += 2;
                }

                k++;

                // The letters of "3rd" were scanned as a word of their own
                if (end > token.End && k < tokens.Count && tokens[k].Start == token.End)
                {
                    read.Taken.Add(tokens[k].Start);
                    k++;
                }

                var written = text[token.Start..token.End];

                foreach (var (part, at) in Parts(written))
                {
                    var item = new Item { Start = start + at, End = start + at + part.Length };

                    if (part.Length <= LongestNumber && DateInFigures.Match(part) is { Success: true } date && DateOf(date) is { } day)
                    {
                        read.Days.Add(day);
                        read.Spans.Add((item.Start, item.End));
                        read.Placed.Add((item.Start, item.End, [.. day.Readings.SelectMany(r => (decimal[])[r.Day, r.Year]).Where(v => v > 0).Distinct()]));

                        // "Signed in 2026" is true of a clause that says "12.01.2026"
                        if (isClause)
                        {
                            read.Figures.AddRange(day.Readings.Select(r => r.Year).Distinct().Select(y => new Figure([y], Measure.None, false)));
                        }

                        continue;
                    }

                    var values = part.Contains('/') || part.Contains(':') ? [] : Readings(part);

                    if (values.Count == 0)
                    {
                        read.Whole.Add(part);
                        read.Spans.Add((item.Start, item.End));
                        continue;
                    }

                    var isLast = at + part.Length == written.Length;
                    var isFirst = at == 0;
                    item.IsPlain = values.Count == 1 && values[0] == decimal.Truncate(values[0]) && part.All(char.IsDigit);
                    item.IsYear = item.IsPlain && part.Length == 4 && values[0] is >= 1000 and < 3000 && end == token.End;

                    // A minus sign: a dash straight before the number, with a gap before it and no number before that
                    if (isFirst && start > 0 && text[start - 1] is '-' or '\u2212' && (start == 1 || char.IsWhiteSpace(text[start - 2]) || text[start - 2] == '(') && !(text[..(start - 1)].TrimEnd() is { Length: > 0 } before && char.IsDigit(before[^1])))
                    {
                        values = [.. values.Select(v => -v)];
                        item.Start = start - 1;
                        item.IsPlain = false;
                    }

                    // "€10", "EUR 10"
                    if (isFirst && self > 0)
                    {
                        var left = tokens[self - 1];

                        // A sign or code that belongs to the number before it is not this number's too
                        var isOurs = Beside(text, tokens, self - 1).Before < 0 || IsForNext(self - 1);

                        if (isOurs && left.Kind == Kind.Sign && text[left.Start] != '%' && (left.End == item.Start || (left.End + 1 == item.Start && IsGap(text[left.End]))))
                        {
                            item.Unit = UnitOf(text[left.Start]);
                            item.Start = left.Start;
                        }
                        else if (isOurs && left.End + 1 == item.Start && IsGap(text[left.End]) && IsCode(text, left))
                        {
                            item.Unit = UnitWords[Lower(left)];
                            item.Start = left.Start;
                            read.Taken.Add(left.Start);
                        }
                    }

                    if (isLast)
                    {
                        var hadUnit = item.Unit;
                        item.End = end;
                        var next = k;
                        Finish(item, ref next, [.. values], mayGrow: true);
                        item.Unit = hadUnit != Measure.None ? hadUnit : item.Unit;
                        item.IsPlain &= item.Unit == Measure.None;
                        item.End = Math.Max(end, item.End);
                        k = next;
                    }
                    else
                    {
                        item.Values = values;
                        item.IsPlain &= item.Unit == Measure.None;
                    }

                    items.Add(item);
                }

                continue;
            }

            var word = Lower(token);
            var isCapital = char.IsUpper(text[token.Start]);

            // "may" is a month only with a capital letter, because it is also an ordinary word
            var month = Array.IndexOf(Months, word) + 1;
            month = word == "may" && !isCapital ? 0 : month == 0 && isCapital && ShortMonths.TryGetValue(word, out var cut) ? cut : month;

            if (month > 0)
            {
                items.Add(new Item { Start = token.Start, End = token.End, Month = month });
                read.Taken.Add(token.Start);
                k++;
                continue;
            }

            var weekday = Array.FindIndex(Weekdays, d => d == word || d + "s" == word);
            weekday = weekday < 0 && isCapital && ShortWeekdays.TryGetValue(word, out var shortDay) ? shortDay : weekday;

            if (weekday >= 0)
            {
                read.Weekdays.Add(weekday);
                read.Taken.Add(token.Start);
                k++;
                continue;
            }

            if (Small.ContainsKey(word) || Large.ContainsKey(word) || IsOrdinal(word, k))
            {
                var item = new Item { Start = token.Start, IsWord = true };
                var (value, next, isOrdinal) = Words(k);
                item.IsOne = value == 1 && next == k + 1 && word == "one";
                item.IsPlain = value == decimal.Truncate(value) && (isOrdinal || next == k + 1 || value < 100);

                for (var taken = k; taken < next; taken++)
                {
                    read.Taken.Add(tokens[taken].Start);
                }

                Finish(item, ref next, [value], mayGrow: false);
                items.Add(item);
                k = next;
                continue;
            }

            if (word is "half" or "twice" or "double" or "thrice")
            {
                items.Add(new Item { Start = token.Start, End = token.End, Values = [word == "half" ? 0.5m : word == "thrice" ? 3 : 2] });
            }
            else if (isClause && Single.Contains(word))
            {
                var one = new Item { Start = token.Start, End = token.End };
                var next = k + 1;

                if (word is not "per")
                {
                    Finish(one, ref next, [1], mayGrow: false);
                }

                read.Ones.Add(one.Unit);
            }

            items.Add(new Item { Start = token.Start, End = token.End, IsWord = true, IsUsed = true });
            k++;
        }

        // "Second" is a stretch of time after a number or "a", and the place in a row otherwise
        bool IsOrdinal(string word, int index) =>
            Ordinals.ContainsKey(word) && !(word == "second" && index > 0 && IsNext(index)
                                            && (tokens[index - 1].Kind == Kind.Number || (Lower(tokens[index - 1]) is var before && (Small.ContainsKey(before) || Large.ContainsKey(before) || Single.Contains(before)))));

        // "Two hundred and fifty" is one number. It ends where the next word would begin another: "one two" is two numbers
        (decimal Value, int Next, bool IsOrdinal) Words(int from)
        {
            decimal total = 0;
            decimal current = 0;
            var (any, index, wasLarge) = (false, from, false);

            while (index < tokens.Count && tokens[index].Kind == Kind.Word && (index == from || IsNext(index, mayHyphen: true)))
            {
                var word = Lower(tokens[index]);

                if (word == "and")
                {
                    // "And" joins only after "hundred" or "thousand", and only when a number follows
                    if (!wasLarge || !IsNextWord(index + 1) || !(Small.ContainsKey(Lower(tokens[index + 1])) || IsOrdinal(Lower(tokens[index + 1]), index + 1)))
                    {
                        break;
                    }

                    index++;
                    continue;
                }

                var isOrdinal = !Small.ContainsKey(word) && !Large.ContainsKey(word) && IsOrdinal(word, index);
                var isSmall = Small.TryGetValue(word, out var small) || (isOrdinal && Ordinals.TryGetValue(word, out small) && small < 100);

                if (isSmall)
                {
                    if (!any || (current == 0 && total > 0))
                    {
                        current = small;
                    }
                    else if ((small < 10 && current % 100 >= 20 && current % 10 == 0) || (current > 0 && current % 100 == 0))
                    {
                        current += small;
                    }
                    else
                    {
                        break;
                    }

                    wasLarge = false;
                }
                else if (Large.TryGetValue(word, out var times) || (isOrdinal && Ordinals.TryGetValue(word, out var place) && (times = place) > 0))
                {
                    if (!any)
                    {
                        current = times;
                    }
                    else if (times == 100 && current is > 0 and < 100)
                    {
                        current *= 100;
                    }
                    else if (times > 100 && current > 0)
                    {
                        total += SafeTimes(current, times);
                        current = 0;
                    }
                    else
                    {
                        break;
                    }

                    wasLarge = true;
                }
                else
                {
                    break;
                }

                any = true;
                index++;

                if (isOrdinal)
                {
                    return (total + current, index, true);
                }
            }

            // An "and" that was passed over and joined nothing is not part of the number
            while (index > from && Lower(tokens[index - 1]) == "and")
            {
                index--;
            }

            return (total + current, index, false);
        }

        Dates(text, items, read);

        foreach (var item in items.Where(i => i is { Values: not null, IsUsed: false }))
        {
            read.Figures.Add(new Figure(isClause ? item.Values! : [item.Values![0]], item.Unit, item.IsOne));
            read.Spans.Add((item.Start, item.End));
            read.Placed.Add((item.Start, item.End, isClause ? item.Values! : [item.Values![0]]));
        }

        return read;
    }

    private static decimal SafeTimes(decimal value, decimal times)
    {
        try
        {
            return value * times;
        }
        catch (OverflowException)
        {
            // A number too large to hold is still a number that no clause will have
            return decimal.MaxValue;
        }
    }

    /// <summary>"10-12" is two numbers. A date written with hyphens is one.</summary>
    private static IEnumerable<(string Part, int At)> Parts(string written)
    {
        if (!written.Contains('-') || (written.Length <= LongestNumber && DateInFigures.IsMatch(written)))
        {
            yield return (written, 0);
            yield break;
        }

        var at = 0;

        foreach (var part in written.Split('-'))
        {
            yield return (part, at);
            at += part.Length + 1;
        }
    }

    private static Day? DateOf(Match date)
    {
        // "\d" also takes the digits of other scripts ("٢٠٢٦"), which are read as no date
        if (!date.Value.All(c => char.IsAsciiDigit(c) || c is '.' or '/' or '-'))
        {
            return null;
        }

        int Number(int group) => int.Parse(date.Groups[group].Value, NumberStyles.None, CultureInfo.InvariantCulture);
        var (a, b, c) = (Number(1), Number(3), Number(4));
        var (first, last) = (date.Groups[1].Length, date.Groups[4].Length);
        static int Year(int year, int digits) => digits <= 2 ? 2000 + year : year;
        static bool IsDay(int day, int month) => day is >= 1 and <= 31 && month is >= 1 and <= 12;

        if (first == 4)
        {
            return IsDay(c, b) && last <= 2 ? new Day([(c, b, a)], (a, b, c), true) : null;
        }

        if (first > 2 || last is not (2 or 4))
        {
            return null;
        }

        var year = Year(c, last);
        List<(int, int, int)> readings = [];

        if (IsDay(a, b))
        {
            readings.Add((a, b, year));
        }

        if (IsDay(b, a) && a != b)
        {
            readings.Add((b, a, year));
        }

        return readings.Count == 0 ? null : new Day(readings, (a, b, year));
    }

    /// <summary>Puts a month together with the day and the year that stand beside it: "31 March 2026", "31st of March", "March 31, 2026", "May 2026".</summary>
    private static void Dates(string text, List<Item> items, Read read)
    {
        string Between(Item left, Item right) => text[left.End..right.Start];
        static bool IsDayNumber(Item item) => item is { Values: [var value], IsPlain: true, IsUsed: false } && value is >= 1 and <= 31;

        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Month == 0)
            {
                continue;
            }

            var month = items[i];
            var (day, year, start, end, last) = (0, 0, month.Start, month.End, i);

            if (i > 0 && IsDayNumber(items[i - 1]) && Between(items[i - 1], month) is " " or ". " or "\u00A0")
            {
                (day, start) = ((int)items[i - 1].Values![0], items[i - 1].Start);
                items[i - 1].IsUsed = true;
            }
            else if (i > 1 && IsDayNumber(items[i - 2]) && items[i - 1].IsWord && text[items[i - 1].Start..items[i - 1].End] == "of" && Between(items[i - 2], items[i - 1]) == " " && Between(items[i - 1], month) == " ")
            {
                (day, start) = ((int)items[i - 2].Values![0], items[i - 2].Start);
                items[i - 2].IsUsed = true;
            }
            else if (i + 1 < items.Count && IsDayNumber(items[i + 1]) && !items[i + 1].IsWord && Between(month, items[i + 1]) is " " or ". " or "\u00A0")
            {
                (day, end, last) = ((int)items[i + 1].Values![0], items[i + 1].End, i + 1);
                items[i + 1].IsUsed = true;
            }

            // The year stays a number of its own as well: "signed in 2026" is true of "12 January 2026"
            if (last + 1 < items.Count && items[last + 1] is { IsYear: true, IsUsed: false } after && Between(items[last], after) is " " or ", " or "\u00A0")
            {
                year = (int)after.Values![0];
            }

            read.Days.Add(new Day([(day, month.Month, year)]));
            read.Spans.Add((start, end));
            read.Placed.Add((start, end, [.. ((decimal[])[day, year]).Where(v => v > 0)]));
        }
    }

    private static bool IsSame(Day claimed, Day said)
    {
        if (claimed.Written is { } written)
        {
            return said.Written is { } other
                ? claimed.IsYearFirst == said.IsYearFirst ? written == other : claimed.Readings.Intersect(said.Readings).Any()
                : said.Readings.Any(s => s.Day > 0 && s.Year > 0 && claimed.Readings.Contains(s));
        }

        var (day, month, year) = claimed.Readings[0];
        return said.Readings.Any(s => s.Month == month && (day == 0 || s.Day == day) && (year == 0 || s.Year == year));
    }

    /// <summary>A word of a sentence that has a capital letter.</summary>
    /// <param name="IsFirst">It begins a sentence, so it may be an ordinary word.</param>
    /// <param name="IsCapitals">It is written in capitals throughout, which an ordinary word never is.</param>
    public readonly record struct Name(string Word, bool IsFirst, bool IsCapitals);

    /// <summary>The words of a sentence that have a capital letter and are no number and no date.</summary>
    public static List<Name> Names(string sentence) => Names(sentence, Of(sentence, isClause: false));

    private static List<Name> Names(string sentence, Read read)
    {
        var names = new List<Name>();

        foreach (var token in Scan(sentence))
        {
            if (token.Kind != Kind.Word || !char.IsUpper(sentence[token.Start]) || read.Taken.Contains(token.Start))
            {
                continue;
            }

            var word = sentence[token.Start..token.End];

            if (word is "I")
            {
                continue;
            }

            // What stands before it, past any quote mark or bracket: nothing, the end of a sentence, a colon, or a dash with a gap
            var before = sentence[..token.Start].TrimEnd('"', '\'', '(', '\u201C', '\u2018');
            var trimmed = before.TrimEnd();
            var isFirst = trimmed.Length == 0 || (trimmed.Length < before.Length && trimmed[^1] is '.' or '!' or '?' or ':' or ';' or '-' or '\u2013' or '\u2014');
            names.Add(new Name(word, isFirst, word.Length > 1 && word.All(c => !char.IsLetter(c) || char.IsUpper(c))));
        }

        return names;
    }

    /// <summary>The words of a text, as names are compared.</summary>
    public static HashSet<string> Keys(string text) => [.. Scan(text).Where(t => t.Kind == Kind.Word).Select(t => Key(text[t.Start..t.End]))];

    /// <summary>The words of a text as they are written, with where each begins.</summary>
    public static IEnumerable<(string Word, int Start)> WordsOf(string text) => Scan(text).Where(t => t.Kind == Kind.Word).Select(t => (text[t.Start..t.End], t.Start));

    /// <summary>A word as names are compared: without capitals, a possessive or a plural.</summary>
    public static string Key(string word)
    {
        var lower = word.ToLowerInvariant();
        var bare = lower.EndsWith("'s", StringComparison.Ordinal) || lower.EndsWith("\u2019s", StringComparison.Ordinal) ? lower[..^2] : lower;

        // Terms of service call their parties "You" and "We": "your" names the same party as "you"
        if (bare is "your" or "yours" or "our" or "ours" or "us")
        {
            return bare[0] == 'y' ? "you" : "we";
        }

        return bare.Length > 3 && bare.EndsWith('s') && !bare.EndsWith("ss", StringComparison.Ordinal) ? bare[..^1] : bare;
    }

    /// <summary>Every value that the numbers of a text may have.</summary>
    /// <remarks>The day and the year of a date count too: "31 March" that became "30 June" is a 31 that became a 30.</remarks>
    public static HashSet<decimal> Values(string text, bool isClause)
    {
        var read = Of(text, isClause);
        return [.. read.Figures.SelectMany(f => f.Values), .. read.Days.SelectMany(d => d.Readings).SelectMany(r => (decimal[])[r.Day, r.Year]).Where(v => v > 0)];
    }

    /// <summary>Whether a sentence's number is among those of the words it is checked against. A number that says what it counts ("EUR 30", "30%", "30 days") needs the same number counting the same thing;
    /// a bare number needs only its value.</summary>
    private static bool IsSaid(Figure claimed, Read said, bool withUnits) =>
        said.Figures.Any(s => (!withUnits || claimed.Unit == Measure.None || s.Unit == claimed.Unit) && s.Values.Contains(claimed.Values[0]))
        || (claimed.IsOne && (!withUnits || claimed.Unit == Measure.None ? said.Ones.Count > 0 : said.Ones.Contains(claimed.Unit)));

    /// <summary>What in a sentence the given words do not confirm, or null: a number, an amount with its currency, a rate, a length of time, a date, a weekday, or a word with a capital letter.</summary>
    /// <param name="said">The words that the sentence is about.</param>
    /// <param name="alsoKnown">Words that may be named although they are not among them, as <see cref="Key"/> gives them.</param>
    /// <param name="withUnits">False when the words are only the ones that changed: of "30 days" that became "60 days" only the numbers changed, and a sentence that says "60 days" names nothing else.</param>
    public static Why? Unproven(string sentence, string said, IReadOnlySet<string>? alsoKnown = null, bool withUnits = true)
    {
        var (claimed, has) = (Of(sentence, isClause: false), Of(said, isClause: true));

        if (claimed.Figures.Any(c => !IsSaid(c, has, withUnits)) || claimed.Whole.Any(c => !has.Whole.Contains(c)))
        {
            return Why.Number;
        }

        foreach (var day in claimed.Days.Where(c => !has.Days.Any(s => IsSame(c, s))))
        {
            // The month is there and the day or the year is another: that is a wrong number
            return has.Days.Any(s => s.Readings.Select(r => r.Month).Intersect(day.Readings.Select(r => r.Month)).Any()) ? Why.Number : Why.Date;
        }

        if (!claimed.Weekdays.IsSubsetOf(has.Weekdays))
        {
            return Why.Date;
        }

        var known = Keys(said);
        return Names(sentence, claimed).Any(n => !known.Contains(Key(n.Word)) && alsoKnown?.Contains(Key(n.Word)) != true && !(n.IsFirst && !n.IsCapitals && Openers.Contains(n.Word.ToLowerInvariant()))) ? Why.Name : null;
    }
}
