/// <summary>Checks whether somebody really said a number. The AI points at the words, and this looks whether they are there.</summary>
public static partial class Quotes
{
    [GeneratedRegex(@"\d+(?:[.,:\u00a0\u202f ]\d+)*")]
    private static partial Regex Numbers();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Space();

    /// <summary>The largest number that may be said in words only, such as "two chairs". No code here knows the number words of every language.</summary>
    private const double MostInWords = 100;

    /// <summary>Whether the words are in a text, whatever their case and spacing.</summary>
    public static bool IsIn(string quote, string text) => Tidy(quote) is { Length: > 1 } wanted && Tidy(text).Contains(wanted, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a text gives a number, and the quote is where.</summary>
    /// <param name="isCount">Whether it counts people or things, so that it may be said in words.</param>
    public static bool Gives(string quote, double value, string text, bool isCount)
    {
        if (!IsIn(quote, text))
        {
            return false;
        }

        var numbers = NumbersIn(quote).ToList();
        return numbers.Count > 0 ? numbers.Any(n => Math.Abs(n - value) <= Math.Max(1e-6, Math.Abs(value) * 1e-6)) : isCount && value <= MostInWords && value == Math.Round(value);
    }

    /// <summary>Every number in a text, read in each way that people write them: 1,200 may be a thousand and 1,2 is not.</summary>
    public static IEnumerable<double> NumbersIn(string text)
    {
        foreach (Match match in Numbers().Matches(text))
        {
            var plain = match.Value.Replace('\u00a0', ' ').Replace('\u202f', ' ');

            if (double.TryParse(plain.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            {
                yield return number;
            }

            // Thousands come in threes, and a decimal part may follow
            var groups = plain.Split(' ', ',', '.');

            if (groups.Length > 1 && groups[0].Length <= 3 && groups[1].Length == 3)
            {
                var whole = groups.TakeWhile((g, i) => i == 0 || g.Length == 3).ToList();
                var rest = groups.Length > whole.Count ? $".{groups[whole.Count]}" : "";

                if (double.TryParse(string.Concat(whole) + rest, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var large))
                {
                    yield return large;
                }
            }

            foreach (var part in plain.Split(' ', ':').Where(p => p != plain))
            {
                if (double.TryParse(part.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var one))
                {
                    yield return one;
                }
            }
        }
    }

    private static string Tidy(string text) => Space().Replace(text.Replace('’', '\''), " ").Trim(' ', '"', '«', '»', '“', '”', '.', ',');
}
