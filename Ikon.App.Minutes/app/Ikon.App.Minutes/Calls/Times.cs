/// <summary>The numbers, weekdays and months in some words, whatever language they are in.</summary>
public sealed record Times(IReadOnlySet<string> Numbers, IReadOnlySet<int> Days, IReadOnlySet<int> Months)
{
    private const int LongestEnding = 3;
    private static readonly ConcurrentDictionary<string, (string[] Days, string[] Months)> Names = new();
    private static readonly ConditionalWeakTable<string, Times> Known = new();

    /// <summary>What the words say. It is asked for each line at every change, so it is kept as long as the text is.</summary>
    public static Times Of(string text) => Known.GetValue(text, static text =>
    {
        var words = WordsIn(text).ToList();
        return new Times(
            Grounding.NumbersOf(text).ToHashSet(),
            words.SelectMany(w => Languages.All.Select(l => IndexOf(NamesOf(l.Code).Days, w.Value))).Where(d => d >= 0).ToHashSet(),
            words.SelectMany(w => Languages.All.Select(l => IndexOf(NamesOf(l.Code).Months, w.Value))).Where(m => m >= 0).ToHashSet());
    });

    /// <summary>How many of the other's numbers, days and months are here too.</summary>
    public int Shared(Times other) => Numbers.Intersect(other.Numbers).Count() + Days.Intersect(other.Days).Count() + Months.Intersect(other.Months).Count();

    /// <summary>Where the amounts, dates and times stand in the words of a piece.</summary>
    public static IReadOnlyList<(int Start, int Length)> In(string text, string language)
    {
        var (days, months) = NamesOf(language);
        var found = new List<(int From, int To, bool IsDate)>();

        foreach (Match number in Regex.Matches(text, @"(?:[$€£¥]\s?)?\p{Nd}+(?:[.,:]\p{Nd}+)*(?:\s?[%€$£¥])?"))
        {
            found.Add((number.Index, number.Index + number.Length, false));
        }

        foreach (var word in WordsIn(text))
        {
            if (IndexOf(days, word.Value) >= 0)
            {
                found.Add((word.Index, word.Index + word.Length, true));
            }
            // "May" and "March" are other words too, so a month needs a number beside it
            else if (IndexOf(months, word.Value) >= 0 && IsBesideNumber(text[..word.Index], text[(word.Index + word.Length)..], language))
            {
                found.Add((word.Index, word.Index + word.Length, true));
            }
            else if (language == "en" && SpokenNumbers.IsNumber(word.Value))
            {
                found.Add((word.Index, word.Index + word.Length, false));
            }
        }

        // "Thursday the 11th of June" and "two hundred and forty" are one thing each
        var whole = new List<(int From, int To, bool IsDate)>();

        foreach (var next in found.OrderBy(f => f.From))
        {
            if (whole.Count > 0 && whole[^1] is var last && Regex.IsMatch(text[last.To..next.From], last.IsDate || next.IsDate ? @"^(st|nd|rd|th)?[\s,.]*(the|of|den|der)?\s*$" : @"^\s+(and\s+)?$") && (last.IsDate || next.IsDate || !char.IsDigit(text[next.From])))
            {
                whole[^1] = (last.From, next.To, last.IsDate || next.IsDate);
            }
            else
            {
                whole.Add(next);
            }
        }

        // What stands in brackets is a question and no amount
        var gaps = Gaps.Pattern().Matches(text);
        return [.. whole.Where(w => !gaps.Any(g => g.Index < w.To && w.From < g.Index + g.Length)).Select(w => (w.From, w.To - w.From))];
    }

    private static bool IsBesideNumber(string before, string after, string language) =>
        Regex.IsMatch(before, @"\p{Nd}(st|nd|rd|th)?\p{P}?\s*(of\s+)?$") || Regex.IsMatch(after, @"^\s*(the\s+)?\p{Nd}")
        || (language == "en" && (SpokenNumbers.IsNumber(Regex.Match(before, @"(\p{L}+)\s+(of\s+)?$").Groups[1].Value) || SpokenNumbers.IsNumber(Regex.Match(after, @"^\s+(the\s+)?(\p{L}+)").Groups[2].Value)));

    private static IEnumerable<Match> WordsIn(string text) => Regex.Matches(text, @"[\p{L}\p{M}]+");

    /// <summary>Which name a word is, also with an ending such as that of "torstaina".</summary>
    private static int IndexOf(string[] names, string word)
    {
        word = word.ToLowerInvariant();
        return Array.FindIndex(names, name => name.Length > 0 && (word == name
            || (name.Length >= 5 && word.Length >= name.Length && word.Length <= name.Length + LongestEnding && word.StartsWith(name[..^1], StringComparison.Ordinal))
            // Chinese and Japanese write without spaces
            || (name.Length >= 2 && name[0] >= 0x3040 && word.Contains(name, StringComparison.Ordinal))));
    }

    private static (string[] Days, string[] Months) NamesOf(string language) => Names.GetOrAdd(language, static language =>
    {
        var format = CultureInfo.GetCultureInfo(language == "no" ? "nb" : language).DateTimeFormat;
        return ([.. format.DayNames.Select(Lower)], [.. format.MonthNames.Take(12).Select(Lower)]);

        static string Lower(string name) => name.ToLowerInvariant();
    });
}
