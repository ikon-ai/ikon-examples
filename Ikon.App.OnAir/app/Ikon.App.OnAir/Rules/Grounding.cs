/// <summary>
/// The figures, names and dates in a piece of text. A turn that a model wrote is voiced only when every one of them is in the passages of its segment.
/// What a figure counts is not compared: "12,000 percent" passes where the passages have 12,000 euros.
/// English only: number words, months and weekdays of other languages are not read.
/// </summary>
public sealed class Facts
{
    /// <summary>Every number, as a value with its magnitude: "12,000", "12000" and "twelve thousand" are the same figure, and "4.2 million" is 4200000 and never 4.2.</summary>
    public HashSet<decimal> Figures { get; } = [];

    /// <summary>Months, weekdays and quarters, such as "mar", "tue" and "q3".</summary>
    public HashSet<string> Dates { get; } = new(StringComparer.Ordinal);

    /// <summary>Words written with a capital that are taken for names, in lower case: any such word inside a sentence, and one that begins a sentence unless it is an everyday word (<see cref="Ordinary"/>).</summary>
    public HashSet<string> Names { get; } = new(StringComparer.Ordinal);

    /// <summary>Every word, in lower case. A name in a turn is fine when the passages have it as a word at all.</summary>
    public HashSet<string> Words { get; } = new(StringComparer.Ordinal);

    public void Add(Facts other)
    {
        Figures.UnionWith(other.Figures);
        Dates.UnionWith(other.Dates);
        Names.UnionWith(other.Names);
        Words.UnionWith(other.Words);
    }
}

public static partial class Grounding
{
    private static readonly Dictionary<string, int> Small = new(StringComparer.Ordinal)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    private static readonly Dictionary<string, decimal> Scales = new(StringComparer.Ordinal)
    {
        ["hundred"] = 100m, ["thousand"] = 1_000m, ["million"] = 1_000_000m, ["billion"] = 1_000_000_000m, ["trillion"] = 1_000_000_000_000m,
    };

    // After digits only: "4.2m", "300k", "1.1bn"
    private static readonly Dictionary<string, decimal> ShortScales = new(StringComparer.Ordinal)
    {
        ["k"] = 1_000m, ["m"] = 1_000_000m, ["mn"] = 1_000_000m, ["bn"] = 1_000_000_000m, ["b"] = 1_000_000_000m,
    };

    // A small number in words is a figure only before one of these: "three percent", "five years", "two euros". "Two reasons" is ordinary speech
    private static readonly HashSet<string> Units = new(StringComparer.Ordinal)
    {
        "percent", "per", "percentage", "point", "points", "euro", "euros", "dollar", "dollars", "pound", "pounds", "cent", "cents", "pence", "krona", "kronor", "yen", "franc", "francs",
        "year", "years", "month", "months", "week", "weeks", "day", "days", "hour", "hours", "minute", "minutes", "second", "seconds", "quarter", "quarters", "decade", "decades",
        "times", "fold", "people", "employees", "staff", "customers", "users", "sites", "countries", "kilometres", "kilometers", "miles", "metres", "meters", "tonnes", "tons", "kilograms", "degrees",
    };

    // After a small number in words these make it ordinary speech, not a figure: "two reasons", "three of them"
    private static readonly HashSet<string> Countable = new(StringComparer.Ordinal)
    {
        "reason", "reasons", "thing", "things", "point", "points", "part", "parts", "way", "ways", "question", "questions", "side", "sides", "option", "options", "kind", "kinds",
        "word", "words", "sentence", "sentences", "line", "lines", "issue", "issues", "idea", "ideas", "step", "steps", "piece", "pieces", "half", "halves", "of", "or", "more",
        "big", "main", "separate", "different", "other", "others", "hosts", "answers", "readings", "problems", "facts", "figures", "numbers", "items", "examples", "cases", "changes", "rules",
    };

    private static readonly Dictionary<string, string> Months = new(StringComparer.Ordinal)
    {
        ["january"] = "jan", ["february"] = "feb", ["march"] = "mar", ["april"] = "apr", ["june"] = "jun", ["july"] = "jul", ["august"] = "aug", ["september"] = "sep",
        ["october"] = "oct", ["november"] = "nov", ["december"] = "dec", ["jan"] = "jan", ["feb"] = "feb", ["apr"] = "apr", ["jun"] = "jun", ["jul"] = "jul", ["aug"] = "aug",
        ["sep"] = "sep", ["sept"] = "sep", ["oct"] = "oct", ["nov"] = "nov", ["dec"] = "dec",
    };

    private static readonly Dictionary<string, string> Weekdays = new(StringComparer.Ordinal)
    {
        ["monday"] = "mon", ["tuesday"] = "tue", ["wednesday"] = "wed", ["thursday"] = "thu", ["friday"] = "fri", ["saturday"] = "sat", ["sunday"] = "sun",
    };

    // Written with a capital in the middle of a sentence without being anybody's name
    private static readonly HashSet<string> NotNames = new(StringComparer.Ordinal) { "i", "i'm", "i'd", "i'll", "i've", "ok", "okay" };

    // A dot after one of these ends no sentence, so the word after it is held like any word in the middle of one: "Dr. Young"
    private static readonly HashSet<string> Titles = new(StringComparer.Ordinal) { "dr", "mr", "mrs", "ms", "prof", "st", "sr", "jr", "vs", "inc", "ltd", "co", "corp", "mt", "gen", "col", "sen", "rep", "rev", "hon" };

    private static readonly Dictionary<string, int> Ordinals = new(StringComparer.Ordinal) { ["first"] = 1, ["second"] = 2, ["third"] = 3, ["fourth"] = 4 };

    // A space joins digits only as thousands ("12 000", "1 234 567"). Any other two numbers with a space between them are two numbers.
    // A comma between words is a piece of its own, so "five, six" is two numbers too
    [GeneratedRegex(@"(?<![\p{L}\d.,])[1-9]\d{0,2}(?:[ \u00A0]\d{3})+(?:[.,]\d+)?(?!\d)|\d+(?:[.,]\d+)*|[\p{L}][\p{L}\p{Mn}'’\-]*|[.!?…:;,—–\-""“”()\[\]%€$£]")]
    private static partial Regex Token();

    private readonly record struct Piece(string Text, int At, bool IsNumber, bool IsWord)
    {
        public int End => At + Text.Length;
    }

    private static List<Piece> Pieces(string text) =>
        [.. Token().Matches(text).Select(m => new Piece(m.Value, m.Index, char.IsAsciiDigit(m.Value[0]), char.IsLetter(m.Value[0])))];

    private static string Plain(string word) => word.Replace('’', '\'').TrimEnd('\'', '-').ToLowerInvariant();

    /// <summary>The word without "'s", so that "Northgate's" is "northgate".</summary>
    private static string Bare(string word)
    {
        var plain = Plain(word);
        return plain.EndsWith("'s", StringComparison.Ordinal) ? plain[..^2] : plain;
    }

    private static string WordAt(List<Piece> pieces, int at) => at >= 0 && at < pieces.Count && pieces[at].IsWord ? Plain(pieces[at].Text) : "";

    /// <summary>"12,000" and "12.000" and "12 000" are 12000. "4.2" and "4,2" are 4.2, and "0.125" is 0.125.</summary>
    public static decimal? Number(string digits)
    {
        var groups = digits.Split('.', ',', ' ', '\u00A0');

        if (groups.Length == 1)
        {
            return decimal.TryParse(groups[0], NumberStyles.None, CultureInfo.InvariantCulture, out var whole) ? whole : null;
        }

        // Groups of three digits after the first are thousands, unless the number begins with a zero. Otherwise the last group is a decimal part
        var isThousands = groups.Skip(1).All(g => g.Length == 3) && groups[0].Length is >= 1 and <= 3 && groups[0][0] != '0';

        // "4.200" could be either, and a document's own figure is found under both readings
        var joined = isThousands ? string.Concat(groups) : string.Concat(groups[..^1]) + "." + groups[^1];
        return decimal.TryParse(joined, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static decimal Times(decimal value, decimal scale)
    {
        try
        {
            return value * scale;
        }
        catch (OverflowException)
        {
            // A number too large to hold is in no passage either
            return decimal.MaxValue;
        }
    }

    /// <summary>The scale that follows the number at <paramref name="at"/>, such as "million" or the "m" of "4.2m", or null.</summary>
    private static decimal? ScaleAfter(List<Piece> pieces, int at)
    {
        var next = WordAt(pieces, at + 1);

        if (next.Length == 0)
        {
            return null;
        }

        if (Scales.TryGetValue(next, out var scale))
        {
            return scale;
        }

        // "5 m wide" is five metres: a single letter is a scale only when it touches the digits
        return ShortScales.TryGetValue(next, out scale) && (next.Length > 1 || pieces[at + 1].At == pieces[at].End) ? scale : null;
    }

    /// <summary>The scale that the number at <paramref name="at"/> shares with the one after it: "12 to 13 million", "between 14 and 15 million".</summary>
    private static decimal? SharedScale(List<Piece> pieces, int at)
    {
        if (at + 2 >= pieces.Count || !pieces[at + 2].IsNumber)
        {
            return null;
        }

        var between = pieces[at + 1].IsWord ? Plain(pieces[at + 1].Text) : pieces[at + 1].Text;
        return between is "to" or "and" or "or" or "-" or "–" or "—" ? ScaleAfter(pieces, at + 2) : null;
    }

    /// <summary>What a text holds.</summary>
    /// <param name="isSource">The text is a document's own. Where a figure can be read in two ways ("4.200", the 12 of "12 to 13 million"), both are kept.</param>
    public static Facts Of(string text, bool isSource = false)
    {
        var facts = new Facts();
        var pieces = Pieces(text);
        var atStart = true;

        for (var i = 0; i < pieces.Count; i++)
        {
            var piece = pieces[i];

            if (piece.IsNumber)
            {
                atStart = false;

                if (Number(piece.Text) is not { } value)
                {
                    continue;
                }

                // "3rd quarter" is a date and no figure
                if (piece.Text.Length == 1 && value is >= 1 and <= 4 && WordAt(pieces, i + 1) is "st" or "nd" or "rd" or "th" && pieces[i + 1].At == piece.End && WordAt(pieces, i + 2) == "quarter")
                {
                    facts.Dates.Add("q" + piece.Text);
                    i++;
                    continue;
                }

                if (ScaleAfter(pieces, i) is { } scale)
                {
                    facts.Figures.Add(Times(value, scale));
                    i++;
                    continue;
                }

                if (SharedScale(pieces, i) is { } shared)
                {
                    facts.Figures.Add(Times(value, shared));

                    if (isSource)
                    {
                        facts.Figures.Add(value);
                    }

                    continue;
                }

                facts.Figures.Add(value);

                // Both readings of "4.200" in a document
                if (isSource && piece.Text.Contains('.') && decimal.TryParse(piece.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var other))
                {
                    facts.Figures.Add(other);
                }

                continue;
            }

            if (!piece.IsWord)
            {
                if (piece.Text == ".")
                {
                    // "Dr. Jensen" is one sentence
                    atStart = !(i > 0 && pieces[i - 1].IsWord && pieces[i - 1].End == piece.At && Titles.Contains(Plain(pieces[i - 1].Text)));
                }
                else if (piece.Text is "!" or "?" or "…" or ":" or "\"" or "“" or "(" or "—" or "–" or "-")
                {
                    atStart = true;
                }

                continue;
            }

            var plain = Plain(piece.Text);
            var bare = Bare(piece.Text);
            facts.Words.Add(bare);
            var parts = bare.Split('-', StringSplitOptions.RemoveEmptyEntries);

            foreach (var part in parts)
            {
                facts.Words.Add(part);
            }

            // "Q3" is a date and no figure
            if (plain == "q" && i + 1 < pieces.Count && pieces[i + 1].IsNumber && pieces[i + 1].At == piece.End && pieces[i + 1].Text is "1" or "2" or "3" or "4")
            {
                facts.Dates.Add("q" + pieces[i + 1].Text);
                i++;
                atStart = false;
                continue;
            }

            // "the fourth quarter", "third-quarter report"
            if (Ordinals.TryGetValue(parts.Length > 0 ? parts[0] : plain, out var quarter) && (parts.Length == 2 && parts[1] == "quarter" || parts.Length == 1 && WordAt(pieces, i + 1) == "quarter"))
            {
                facts.Dates.Add("q" + quarter.ToString(CultureInfo.InvariantCulture));
            }

            // A number in words, such as "twelve thousand", "forty-two", "a million" or "half a billion"
            if (WordNumber(pieces, i) is var (wordValue, length, hasScale) && length > 0)
            {
                // "four point two" is 4.2, and always a figure
                var decimals = "";

                if (!hasScale && WordAt(pieces, i + length) == "point")
                {
                    for (var d = i + length + 1; d < pieces.Count && pieces[d].IsWord && Small.TryGetValue(Plain(pieces[d].Text), out var digit) && digit < 10; d++)
                    {
                        decimals += digit.ToString(CultureInfo.InvariantCulture);
                    }
                }

                if (decimals.Length > 0)
                {
                    var spoken = wordValue + decimal.Parse("0." + decimals, CultureInfo.InvariantCulture);
                    var after = i + length + 1 + decimals.Length;

                    // "four point two billion" is not 4.2
                    if (Scales.TryGetValue(WordAt(pieces, after), out var spokenScale))
                    {
                        spoken = Times(spoken, spokenScale);
                        after++;
                    }

                    facts.Figures.Add(spoken);
                    i = after - 1;
                    atStart = false;
                    continue;
                }

                var following = i + length < pieces.Count ? pieces[i + length] : default;
                var unit = following.IsWord ? Plain(following.Text) : following.Text ?? "";

                // A small number in words is ordinary speech before a countable thing ("two reasons"), and "one" is a figure only before a unit.
                // Anywhere else it is a figure: "the other eight" is a number that somebody worked out
                var isOrdinary = wordValue <= 1 || Countable.Contains(unit);

                if (hasScale || wordValue >= 11 || Units.Contains(unit) || unit == "%" || !isOrdinary)
                {
                    // "One day" and "one point" are ordinary speech
                    if (!(wordValue == 1 && !hasScale && unit is "day" or "point" or "second" or "quarter"))
                    {
                        facts.Figures.Add(wordValue);
                    }
                }

                i += length - 1;
                atStart = false;
                continue;
            }

            var isCapital = char.IsUpper(piece.Text[0]);

            if (Months.TryGetValue(plain, out var month) && (isCapital || isSource))
            {
                facts.Dates.Add(month);
            }
            else if (plain == "may" && isCapital && IsMay(pieces, i, atStart))
            {
                facts.Dates.Add("may");
            }
            else if (Weekdays.TryGetValue(plain, out var weekday))
            {
                facts.Dates.Add(weekday);
            }
            else if (isCapital && !NotNames.Contains(plain) && (!atStart || !Ordinary.Is(bare)))
            {
                // Where a sentence begins, every word has a capital, so only a word that is no everyday word is taken for a name there: "Goldman thinks otherwise"
                facts.Names.Add(bare);
            }

            atStart = false;
        }

        return facts;
    }

    private static bool IsMay(List<Piece> pieces, int at, bool atStart)
    {
        var next = at + 1 < pieces.Count ? pieces[at + 1] : default;
        var before = at > 0 && pieces[at - 1].IsWord ? Plain(pieces[at - 1].Text) : "";
        return next.IsNumber || !atStart && before is "in" or "of" or "by" or "since" or "until" or "from" or "during" or "last" or "next" or "this" or "early" or "late" or "mid";
    }

    /// <summary>A number below a hundred in one word: "seven", "seventeen", "seventy", "seventy-two".</summary>
    private static bool IsBelowHundred(string word, out int value, out bool isTens)
    {
        value = 0;
        isTens = false;
        var parts = word.Split('-');

        if (parts.Length == 1 && Small.TryGetValue(word, out value))
        {
            isTens = value >= 20;
            return true;
        }

        if (parts.Length == 2 && Small.TryGetValue(parts[0], out var tens) && tens >= 20 && Small.TryGetValue(parts[1], out var units) && units is >= 1 and <= 9)
        {
            value = tens + units;
            return true;
        }

        return false;
    }

    /// <summary>Reads a number in words that starts at <paramref name="at"/>.</summary>
    /// <returns>Its value, how many pieces it takes, and whether it has a scale such as "hundred", which makes it a figure whatever follows.</returns>
    private static (decimal Value, int Length, bool HasScale) WordNumber(List<Piece> pieces, int at)
    {
        decimal total = 0, current = 0;
        var length = 0;
        var hasScale = false;

        // What the part since the last scale has: a number yet, a "hundred", tens that a unit may follow
        var (hasNumber, hasHundred, openTens) = (false, false, false);
        var i = at;
        var first = WordAt(pieces, at);

        // "half a billion", "a million", "a dozen": no number word, and a figure all the same
        if (first == "half" && WordAt(pieces, at + 1) is "a" or "an" && IsScale(WordAt(pieces, at + 2)))
        {
            (current, hasNumber, i) = (0.5m, true, at + 2);
        }
        else if (first is "a" or "an" && IsScale(WordAt(pieces, at + 1)))
        {
            (current, hasNumber, i) = (1, true, at + 1);
        }
        else if (IsScale(first))
        {
            (current, hasNumber) = (1, true);
        }

        for (; i < pieces.Count && pieces[i].IsWord; i++)
        {
            var word = Plain(pieces[i].Text);

            if (IsBelowHundred(word, out var value, out var isTens))
            {
                if (!hasNumber || hasHundred && current % 100 == 0)
                {
                    current += value;
                }
                else if (openTens && value is >= 1 and <= 9)
                {
                    // "twenty four"
                    current += value;
                    isTens = false;
                }
                else if (!hasScale && i == at + 1 && current is >= 10 and <= 99 && value is >= 10 and <= 99)
                {
                    // "twenty twenty-four" is a year
                    return (current * 100 + value, 2, true);
                }
                else
                {
                    // "five six" is two numbers
                    break;
                }

                (hasNumber, openTens) = (true, isTens);
            }
            else if (word == "dozen" && hasNumber)
            {
                current *= 12;
                (hasScale, openTens) = (true, false);
            }
            else if (Scales.TryGetValue(word, out var scale) && hasNumber)
            {
                hasScale = true;

                if (scale == 100m)
                {
                    current *= 100m;
                    (hasHundred, openTens) = (true, false);
                }
                else
                {
                    total += Times(current, scale);
                    current = 0;
                    (hasNumber, hasHundred, openTens) = (false, false, false);
                }
            }
            else if (word == "and" && hasScale && IsBelowHundred(WordAt(pieces, i + 1), out _, out _))
            {
                // "three hundred and fifty"
                continue;
            }
            else
            {
                break;
            }

            length = i - at + 1;
        }

        return length > 0 ? (total + current, length, hasScale) : (0, 0, false);
    }

    private static bool IsScale(string word) => word == "dozen" || Scales.ContainsKey(word);

    /// <summary>Everything the passages hold.</summary>
    public static Facts OfSource(IEnumerable<string> passages)
    {
        var all = new Facts();

        foreach (var passage in passages)
        {
            all.Add(Of(passage, isSource: true));
        }

        return all;
    }

    /// <summary>Holds a turn to its passages.</summary>
    /// <param name="say">What a model wrote for a host to say.</param>
    /// <param name="source">What the passages of the segment hold.</param>
    /// <param name="known">Names that may always be said: the hosts' own.</param>
    /// <returns>Null when every figure, name and date in it is in the passages. Otherwise what is not, in words a model can act on.</returns>
    public static string? WhyNot(string say, Facts source, IReadOnlySet<string> known)
    {
        var said = Of(say);
        var figures = said.Figures.Where(f => !source.Figures.Contains(f)).ToList();

        if (figures.Count > 0)
        {
            return $"the figure {figures[0].ToString("0.############", CultureInfo.InvariantCulture)} is not in the passages";
        }

        var dates = said.Dates.Where(d => !source.Dates.Contains(d)).ToList();

        if (dates.Count > 0)
        {
            return $"the date \"{dates[0]}\" is not in the passages";
        }

        var names = said.Names.Where(n => !known.Contains(n) && !source.Words.Contains(n) && !n.Split('-').All(p => source.Words.Contains(p) || known.Contains(p))).ToList();
        return names.Count > 0 ? $"the name \"{names[0]}\" is not in the passages" : null;
    }
}
