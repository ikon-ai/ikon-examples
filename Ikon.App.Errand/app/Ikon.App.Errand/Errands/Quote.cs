using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>Finds quoted words on a page. A quote counts only when its words stand there one after another, whatever a model says.</summary>
public static partial class Quote
{
    // A number with this many digits is taken for a phone number, which every page breaks up in its own way
    private const int LongNumber = 5;

    /// <summary>The words as the page has them, or null when they aren't there.</summary>
    public static string? Find(string page, string quote) => Place(page, quote) is { } at ? page[at.Start..at.End].Trim() : null;

    /// <summary>What stands around a quote, up to the ends of the lines it is in.</summary>
    public static (string Before, string Words, string After) Around(string page, string quote, int reach = 160)
    {
        if (Place(page, quote) is not { } at)
        {
            return ("", quote, "");
        }

        var from = Math.Max(0, at.Start - reach);
        var to = Math.Min(page.Length, at.End + reach);

        // Start and end between words
        while (from > 0 && from < at.Start && !char.IsWhiteSpace(page[from - 1]))
        {
            from++;
        }

        while (to < page.Length && to > at.End && !char.IsWhiteSpace(page[to]))
        {
            to--;
        }

        return (OneLine(page[from..at.Start]), OneLine(page[at.Start..at.End]).Trim(), OneLine(page[at.End..to]));
    }

    private static string OneLine(string text) => Spaces().Replace(text, " ");

    private static (int Start, int End)? Place(string page, string quote)
    {
        var (words, _) = Read(quote);

        if (words.Length < 2)
        {
            return null;
        }

        var (text, places) = Read(page);

        for (var i = text.IndexOf(words, StringComparison.Ordinal); i >= 0; i = text.IndexOf(words, i + 1, StringComparison.Ordinal))
        {
            var end = i + words.Length;

            // "380" is not in "1380", and "dog" is not in "dogma"
            if ((i == 0 || text[i - 1] == ' ' || !char.IsLetterOrDigit(words[0])) && (end == text.Length || text[end] == ' ' || !char.IsLetterOrDigit(words[^1])))
            {
                return (places[i], places[end - 1] + 1);
            }
        }

        return null;
    }

    /// <summary>The text in small letters, with one space for everything that isn't said aloud, and where each letter came from. Signs that change a meaning stay.</summary>
    private static (string Text, List<int> Places) Read(string text)
    {
        var plain = new StringBuilder(text.Length);
        var places = new List<int>(text.Length);

        void Add(char c, int at)
        {
            if (c != ' ' || (plain.Length > 0 && plain[^1] != ' '))
            {
                plain.Append(c);
                places.Add(at);
            }
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is UnicodeCategory.CurrencySymbol or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.Surrogate || c is '%' or '+' or '<' or '>')
            {
                Add(char.ToLowerInvariant(c), i);
            }
            else if (c is '.' or ',' or ':' && i > 0 && i + 1 < text.Length && char.IsDigit(text[i - 1]) && char.IsDigit(text[i + 1]))
            {
                Add(c, i);
            }
            else if (c is '-' or '−' or '–' && i + 1 < text.Length && char.IsDigit(text[i + 1]))
            {
                Add('-', i);
            }
            else if (char.GetUnicodeCategory(c) != UnicodeCategory.Format)
            {
                Add(' ', i);
            }
        }

        if (plain.Length > 0 && plain[^1] == ' ')
        {
            plain.Length--;
            places.RemoveAt(places.Count - 1);
        }

        return (plain.ToString(), places);
    }

    /// <summary>Every number that the words can mean. "1.234" is both 1.234 and 1234, because pages write it both ways.</summary>
    public static IReadOnlyList<double> NumbersIn(string text)
    {
        var found = new List<double>();

        foreach (Match match in Number().Matches(text))
        {
            found.AddRange(ReadAsOne(match.Value));

            // "2 120" can be one number or two
            foreach (var part in match.Value.Split((char[]?)[' ', '\u00a0', '\u202f', '\u2009'], StringSplitOptions.RemoveEmptyEntries))
            {
                found.AddRange(Parse(part.Replace(',', '.')));
            }
        }

        return found;
    }

    private static IEnumerable<double> ReadAsOne(string number)
    {
        var digits = Gaps().Replace(number, "");
        var last = digits.LastIndexOfAny(['.', ',']);
        return Parse(DigitsOnly(digits)).Concat(last > 0 ? Parse($"{DigitsOnly(digits[..last])}.{digits[(last + 1)..]}") : []);
    }

    private static IEnumerable<double> Parse(string digits) => double.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? [number] : [];

    public static bool Has(string quote, double number) => NumbersIn(quote).Any(n => Math.Abs(n - number) < 0.005);

    /// <summary>Whether every number in a value is also in the quote, so that no figure is made up.</summary>
    public static bool Carries(string quote, string value)
    {
        var numbers = NumbersIn(quote);
        var parts = Digits().Matches(quote).Select(m => m.Value.TrimStart('0')).ToHashSet();
        return Number().Matches(value).All(whole => ReadAsOne(whole.Value).Any(n => numbers.Contains(n)) || Digits().Matches(whole.Value).All(m => parts.Contains(m.Value.TrimStart('0')) || numbers.Contains(double.Parse(m.Value, CultureInfo.InvariantCulture)) || (m.Length >= LongNumber && DigitsOnly(quote).Contains(m.Value, StringComparison.Ordinal))));
    }

    /// <summary>Whether a place is named, also with an ending: "Sastamalassa", "Lopelle".</summary>
    public static bool Names(string quote, string place)
    {
        var name = Letters().Match(place).Value;
        var stem = name[..Math.Min(name.Length, Math.Max(3, name.Length - 2))];
        return stem.Length > 0 && Letters().Matches(quote).Any(w => w.Value.StartsWith(stem, StringComparison.OrdinalIgnoreCase));
    }

    public static string DigitsOnly(string text) => string.Concat(text.Where(char.IsAsciiDigit));

    [GeneratedRegex(@"\d+(?:[.,\u0020\u00a0\u202f\u2009]\d+)*")]
    private static partial Regex Number();

    [GeneratedRegex(@"[\u0020\u00a0\u202f\u2009]")]
    private static partial Regex Gaps();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Letters();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
