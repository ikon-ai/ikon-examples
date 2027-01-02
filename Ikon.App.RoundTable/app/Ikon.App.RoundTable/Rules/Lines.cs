/// <summary>The figures in a piece of text. An adviser may only use figures that the person gave.</summary>
public static partial class Numbers
{
    private static readonly Dictionary<string, long> Small = new(StringComparer.Ordinal)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    private static readonly Dictionary<string, long> Large = new(StringComparer.Ordinal) { ["thousand"] = 1_000, ["million"] = 1_000_000, ["billion"] = 1_000_000_000 };

    private const string Hundred = "hundred";

    // What makes a small number in words an amount of money or a length of time: "five years", "ten euros", "a four-day week"
    private static readonly HashSet<string> Units = new(StringComparer.Ordinal)
    {
        "year", "years", "month", "months", "week", "weeks", "day", "days", "hour", "hours", "minute", "minutes", "decade", "decades",
        "euro", "euros", "dollar", "dollars", "pound", "pounds", "cent", "cents", "pence", "bucks", "quid", "grand", "crowns", "kronor", "francs", "yen", "rupees",
        "percent", "percentage",
    };

    [GeneratedRegex(@"\d+(?:[.,]\d+)*")]
    private static partial Regex Figure();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Letters();

    /// <summary>
    /// Every figure in the text, written one way: "12,000", "12000" and "twelve thousand" are the same, and so are "2.50" and "2.5".
    /// A number written as English words is a figure when it carries a magnitude (a hundred, twelve thousand, half a million), or when a percentage
    /// or a unit of money or time follows it (thirty percent, five years, ten euros). A plain small count of things is ordinary speech and no figure:
    /// "two reasons", "three options". "One" is a figure only before such a unit other than a day ("one year", but not "that one" or "one day"), and "a third", "half" and "double" are none.
    /// </summary>
    public static IReadOnlySet<string> Of(string text) => Figure().Matches(text).Select(m => Plain(m.Value)).Concat(InWords(text)).ToHashSet(StringComparer.Ordinal);

    /// <summary>Whether a percentage or a unit of money or time follows here: "percent", "per cent", "%", "years", "-day", "euros".</summary>
    private static bool IsUnitAt(string lower, int at)
    {
        var rest = lower.AsSpan(at).TrimStart(" -");

        if (rest.StartsWith("%"))
        {
            return true;
        }

        var length = 0;

        while (length < rest.Length && char.IsLetter(rest[length]))
        {
            length++;
        }

        var word = rest[..length].ToString();
        return Units.Contains(word) || word == "per" && rest[length..].TrimStart(" -").StartsWith("cent");
    }

    private static bool IsNumberWord(string word) => Small.ContainsKey(word) || Large.ContainsKey(word) || word == Hundred;

    private static IEnumerable<string> InWords(string text)
    {
        var lower = text.ToLowerInvariant();
        var words = Letters().Matches(lower);
        var found = new List<string>();
        long total = 0, current = 0;
        var (count, end, isOnlyOne, isLarge) = (0, 0, false, false);

        void Close()
        {
            // "One day" is seldom a length of time, and "that one" never a number
            var isFigure = isOnlyOne ? IsUnitAt(lower, end) && !lower.AsSpan(end).TrimStart(" -").StartsWith("day") : isLarge || IsUnitAt(lower, end);

            if (count > 0 && isFigure)
            {
                found.Add((total + current).ToString(CultureInfo.InvariantCulture));
            }

            (total, current, count, isOnlyOne, isLarge) = (0, 0, 0, false, false);
        }

        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i].Value;

            // Words of one figure follow each other with only a space or a hyphen between them: "twenty-five", but not "two, three"
            var isJoined = count > 0 && lower[end..words[i].Index].All(c => c is ' ' or '-');

            if (count > 0 && word == "and" && isJoined && i + 1 < words.Count && IsNumberWord(words[i + 1].Value))
            {
                end = words[i].Index + word.Length;
                continue;
            }

            if (!IsNumberWord(word) || !isJoined)
            {
                Close();
            }

            if (Small.TryGetValue(word, out var small))
            {
                current += small;
            }
            else if (word == Hundred)
            {
                current = Math.Max(1, current) * 100;
                isLarge = true;
            }
            else if (Large.TryGetValue(word, out var large))
            {
                total += Math.Max(1, current) * large;
                current = 0;
                isLarge = true;
            }
            else
            {
                continue;
            }

            isOnlyOne = count == 0 && word == "one";
            count++;
            end = words[i].Index + word.Length;
        }

        Close();
        return found;
    }

    public static IReadOnlySet<string> Of(IEnumerable<string> texts) => texts.SelectMany(Of).ToHashSet(StringComparer.Ordinal);

    private static string Plain(string figure)
    {
        // A comma or a point followed by exactly three digits groups thousands. Any other is a decimal mark
        var digits = Regex.Replace(figure, @"[.,](?=\d{3}(?:\D|$))", "");
        digits = digits.Replace(',', '.');

        if (digits.Contains('.'))
        {
            digits = digits.TrimEnd('0').TrimEnd('.');
        }

        digits = digits.TrimStart('0');
        return digits.Length == 0 || digits[0] == '.' ? "0" + digits : digits;
    }

    /// <summary>The figures in the text that are not among the given ones.</summary>
    public static IReadOnlyList<string> Invented(string text, IReadOnlySet<string> given) => [.. Of(text).Where(n => !given.Contains(n))];
}

/// <summary>What a written line has to keep to before an adviser says it.</summary>
public static partial class Lines
{
    /// <summary>A turn is two sentences, said in about ten seconds. The models are asked for less than this.</summary>
    public const int MostWords = 42;

    public const int LeastWords = 3;

    // An adviser is a character at a table, and never talks about how it is made
    private static readonly string[] OutOfCharacter = ["language model", "as an ai", "my prompt", "system prompt", "my instructions", "system message"];

    [GeneratedRegex(@"\S+")]
    private static partial Regex Word();

    public static int WordCount(string words) => Word().Count(words);

    /// <param name="who">The adviser who would say it.</param>
    /// <param name="answering">The adviser it has to answer by name, if any.</param>
    /// <param name="asks">The adviser it says it puts a question to, if any.</param>
    /// <param name="given">The figures that the person gave.</param>
    /// <returns>Why the line is not said, or null.</returns>
    public static string? WhyNotSay(string words, Seat who, Seat? answering, Seat? asks, IReadOnlySet<string> given)
    {
        var count = WordCount(words);

        if (count < LeastWords)
        {
            return "too short";
        }

        if (count > MostWords)
        {
            return "too long";
        }

        if (words.Contains('«') || words.Contains('»') || words.Contains('\n'))
        {
            return "not one spoken line";
        }

        if (Numbers.Invented(words, given).Count > 0)
        {
            return "a figure nobody gave";
        }

        if (Table.Names(words, who))
        {
            return "says its own name";
        }

        if (answering is { } other && !Table.Names(words, other))
        {
            return "does not answer by name";
        }

        if (asks is { } asked && asked != who && !Table.Names(words, asked))
        {
            return "asks somebody it does not name";
        }

        var lower = words.ToLowerInvariant() + " ";

        if (OutOfCharacter.Any(lower.Contains))
        {
            return "out of character";
        }

        return null;
    }
}

/// <summary>What may be shown and said. The table talks about business, so anything a moderation model scores as unsafe is out.</summary>
public static class Friendly
{
    private const double Limit = 0.35;

    /// <param name="scores">What a moderation model found, from 0 to 1. An answer without any score is no check, and a score that is not a number passes nothing.</param>
    public static bool MayShow(IEnumerable<(string Category, double Score)> scores)
    {
        var found = scores.ToList();
        return found.Count > 0 && found.All(s => s.Score < Limit);
    }
}
