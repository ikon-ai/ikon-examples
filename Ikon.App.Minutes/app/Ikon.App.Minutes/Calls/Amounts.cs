/// <summary>A number that can be read in two ways, such as "500" and "1,500" for "the middle one five hundred".</summary>
/// <param name="Shown">As it stands in the line.</param>
/// <param name="Other">The other reading.</param>
public sealed record Doubt(string Shown, string Other);

/// <summary>An amount, a date or a time in a piece, and the line that it came from.</summary>
/// <param name="Field">Which of <see cref="Piece.Words"/> it stands in.</param>
/// <param name="Doubt">Null when the line can be read in one way only.</param>
public sealed record Mark(int Field, int Start, int Length, Line Line, Doubt? Doubt);

/// <summary>
/// Turns what the recognizer writes for a sum back into what was said, and says which sums can be read in two ways. The
/// recognizer makes "$1.90" of "the big one ninety", and it writes a dollar sign where nobody said a currency.
/// </summary>
public static partial class Amounts
{
    private const string Signs = "$€£¥";

    // The words that "one" stands after when it means a thing and not a number
    private static readonly string[] Pointing =
    [
        "small", "smaller", "smallest", "big", "bigger", "biggest", "large", "larger", "largest", "middle", "medium", "first", "second", "third", "fourth", "fifth", "last",
        "other", "new", "old", "cheap", "cheaper", "cheapest", "expensive", "good", "better", "best", "long", "short", "left", "right", "top", "red", "blue", "green", "black", "white", "grey",
    ];

    /// <param name="before">What the same person said just before, without a pause.</param>
    /// <param name="text">The recognizer's finished words.</param>
    /// <param name="drafts">What it thought it heard on the way there.</param>
    /// <param name="named">The signs of the currencies that somebody has named in the call.</param>
    public static (string Text, ImmutableList<Doubt> Doubts) Hear(string before, string text, IReadOnlyList<string> drafts, string named, string language)
    {
        var doubts = ImmutableList<Doubt>.Empty;
        named += NamedIn(text);
        var numbers = drafts.Select(NumbersInOrder).ToList();
        var place = -1;
        text = Sum().Replace(text, sum =>
        {
            place++;
            var (sign, number) = (sum.Groups["sign"].Value.Trim(), sum.Groups["number"].Value);

            if (language == "en" && WithoutOne(number) is { } rest && Before(before + text[..sum.Index]) is var (isPointing, isAfterThe) && (isPointing || isAfterThe) && !drafts.Any(d => d.Contains("thousand", StringComparison.OrdinalIgnoreCase)))
            {
                doubts = doubts.Add(isPointing ? new Doubt(rest, number) : new Doubt(number, rest));
                return isPointing ? $"one {rest}" : number;
            }

            if (numbers.Select(n => n.ElementAtOrDefault(place)).FirstOrDefault(n => SoundsLike(n, Digits(number))) is { } other)
            {
                doubts = doubts.Add(new Doubt(number, other));
                return sign.Length > 0 && named.Contains(sign, StringComparison.Ordinal) ? sign + number : number;
            }

            if (sign.Length > 0 && !named.Contains(sign, StringComparison.Ordinal))
            {
                doubts = doubts.Add(new Doubt(number, sign + number));
                return number;
            }

            return sum.Value;
        });
        return (text, doubts);
    }

    /// <summary>
    /// The signs of the currencies that these words name. The recognizer never invents a euro or a pound, but a dollar sign
    /// counts only with the word.
    /// </summary>
    public static string NamedIn(string text) =>
        string.Concat(text.Where(c => c is '€' or '£' or '¥').Distinct())
        + (Euro().IsMatch(text) ? "€" : "")
        + (Dollar().IsMatch(text) ? "$" : "");

    /// <summary>The words without the signs of currencies that nobody named.</summary>
    public static string WithNamedSigns(string text, string named) =>
        Regex.Replace(text, @"(?<=\p{Nd})\s?[$€£¥]|[$€£¥]\s?(?=\p{Nd})", m => named.Contains(m.Value.Trim(), StringComparison.Ordinal) ? m.Value : "");

    /// <summary>Every amount, date and time of a piece that somebody said, in the order of its words.</summary>
    public static IReadOnlyList<Mark> In(Call call, Piece piece)
    {
        var marks = new List<Mark>();
        var field = 0;

        foreach (var words in piece.Words)
        {
            // The "when" of a task is one time as a whole, however it was said
            var isWhen = field == Piece.WhenField && words.Length > 0 && !Gaps.Pattern().IsMatch(words);

            foreach (var (start, length) in isWhen ? [(0, words.Length)] : Times.In(words, call.Language))
            {
                if (SourceOf(call, piece, words.Substring(start, length)) is var (line, doubt))
                {
                    marks.Add(new Mark(field, start, length, line, doubt));
                }
                else if (isWhen && piece.Lines.Select(call.LineOf).OfType<Line>().LastOrDefault() is { } last)
                {
                    marks.Add(new Mark(field, start, length, last, null));
                }
            }

            field++;
        }

        return marks;
    }

    /// <summary>The words of a mark with the other reading of its number.</summary>
    public static string WithOther(string words, Doubt doubt) =>
        Sum().Replace(words, sum => Digits(sum.Groups["number"].Value) == Digits(doubt.Shown) ? doubt.Other : sum.Value);

    /// <summary>The line that says these words best. One that says them without a doubt counts before one with it, and the newest counts first.</summary>
    private static (Line Line, Doubt? Doubt)? SourceOf(Call call, Piece piece, string words)
    {
        var said = Times.Of(words);
        var mine = piece.Lines.Select(call.LineOf).OfType<Line>().ToList();
        return Best(mine) ?? Best(call.Lines);

        (Line, Doubt?)? Best(IEnumerable<Line> lines) =>
            lines.Where(l => l.PersonId.Length > 0)
                .Select(l => (Line: l, Doubt: l.Doubts.Find(d => said.Numbers.Contains(Digits(d.Shown))), Score: Times.Of(l.Text).Shared(said)))
                .Where(l => l.Score > 0)
                .OrderByDescending(l => l.Score).ThenBy(l => l.Doubt != null).ThenByDescending(l => l.Line.Number)
                .Select(l => ((Line, Doubt?)?)(l.Line, l.Doubt))
                .FirstOrDefault();
    }

    /// <summary>What is left of a number when its first "one" was a word of its own: 500 of 1,500, and 90 of 1.90.</summary>
    private static string? WithoutOne(string number) =>
        OneAndMore().Match(number) is { Success: true } match && match.Groups[1].Value is var rest && !rest.StartsWith('0') ? rest : null;

    private static (bool IsPointing, bool IsAfterThe) Before(string text)
    {
        var words = Grounding.Plain(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var isEnd = words.Length == 0 || text.TrimEnd()[^1] is '.' or ',' or '?' or '!' or ':';
        return isEnd ? (false, false) : (Pointing.Contains(words[^1]) || words[^1] is "this" or "that" or "each" or "which", words.Length > 1 && words[^2] is "the" or "this" or "that" or "each" or "every" or "another");
    }

    /// <summary>Fifteen and fifty, and the other pairs like it.</summary>
    private static bool SoundsLike(string? a, string b) =>
        a is { Length: 2 } && b.Length == 2 && ((a[0] == '1' && b[1] == '0' && a[1] == b[0]) || (b[0] == '1' && a[1] == '0' && b[1] == a[0])) && a[0] != a[1] && b[0] != b[1];

    private static List<string> NumbersInOrder(string text)
    {
        // Spelled out numbers and digits in the order in which they stand
        var numbers = new List<string>();

        foreach (var part in Regex.Split(text, @"(\p{Nd}[\p{Nd}.,]*)"))
        {
            numbers.AddRange(part.Length > 0 && char.IsDigit(part[0]) ? [Digits(part)] : SpokenNumbers.In(Grounding.Plain(part)).Select(n => $"{n}"));
        }

        return numbers;
    }

    private static string Digits(string number) => Grounding.Digits(number);

    [GeneratedRegex(@"(?<sign>[$€£¥]\s?)?(?<number>\p{Nd}+(?:[.,]\p{Nd}+)*)")]
    private static partial Regex Sum();

    [GeneratedRegex(@"^1[.,]?(\p{Nd}{2,3})$")]
    private static partial Regex OneAndMore();

    [GeneratedRegex(@"(?<!\p{L})euro(s|a|n|t|j|lla|ja|jen)?(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Euro();

    [GeneratedRegex(@"(?<!\p{L})(dollar(s|n|i|ia|in|o|it)?|d[oó]lar(es)?)(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Dollar();
}
