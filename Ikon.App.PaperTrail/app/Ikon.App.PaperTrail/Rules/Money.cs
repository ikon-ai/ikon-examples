/// <summary>How amounts are read, rounded and written. Every amount in the app is a decimal: no sum ever goes through a double.</summary>
public static class Money
{
    /// <summary>Currencies that have no cents.</summary>
    private static readonly HashSet<string> Whole = new(StringComparer.Ordinal) { "JPY", "ISK", "HUF", "KRW" };

    /// <summary>The largest amount a receipt can hold here. Anything larger is a misread, such as a bar code taken for a price.</summary>
    public const decimal Largest = 9_999_999.99m;

    /// <summary>The most decimals a quantity or a unit price may have: a pump prints "1,899" a litre and a scale "0,455" kg, and four let a person write "1.8990" to say that the mark is a decimal mark.</summary>
    private const int MostFineDecimals = 4;

    public static int Decimals(string currency) => Whole.Contains(currency) ? 0 : 2;

    /// <summary>The smallest coin of a currency: 0.01, or 1 where there are no cents.</summary>
    public static decimal Unit(string currency) => Decimals(currency) == 0 ? 1m : 0.01m;

    /// <summary>
    /// Rounds half up, away from zero: 0.125 is 0.13 and -0.125 is -0.13. That is how an invoice rounds VAT and how a person rounds by hand.
    /// Banker's rounding (half to even, 0.125 to 0.12) is what .NET does when nothing is said, and it is not used anywhere in this app.
    /// </summary>
    public static decimal Round(decimal amount, string currency = "EUR") => Math.Round(amount, Decimals(currency), MidpointRounding.AwayFromZero);

    /// <summary>
    /// Reads an amount of money as a receipt prints it: "12.50", "12,50", "12:50", "1 234,50", "1,234.50", "1.234,50", "1'234.50", "€ 12,50", "12.50 EUR", "125,00 kr.",
    /// "-3,00", "3,00-", "€ -5,00", "(3.00)", and "125,-" or "125:-", which is 125 without cents.
    /// The last dot or comma is the decimal mark when one or two digits follow it. Three digits after it make it a thousands mark, because no currency in the table has thousandths of a coin.
    /// A currency sign or a short word may stand before or after the number. Anything else between the digits makes the text no amount.
    /// </summary>
    /// <returns>The amount, or null when the text is not one amount.</returns>
    public static decimal? Parse(string? printed) => Read(printed, mostDecimals: 2, mayGroup: true) is [var only] ? only : null;

    /// <summary>
    /// Reads a quantity or a unit price, which may have three decimals: "0,455" kilograms, "1,899" a litre.
    /// "1,899" can also be one thousand eight hundred and ninety-nine, and the text alone does not say which. Then both readings come back, and whoever asks decides with what else is on the line.
    /// </summary>
    /// <returns>No number when the text is not one, one number, or the two it can be: first the one with decimals, then the one with thousands.</returns>
    public static IReadOnlyList<decimal> Readings(string? printed) => Read(printed, MostFineDecimals, mayGroup: true);

    /// <summary>Reads a VAT rate in percent: "25", "25 %" and "25,5%". "0.255" is read as about a quarter of a percent, not as 25.5 %. A rate has no thousands.</summary>
    public static decimal? ParseRate(string? printed) => Read(printed?.Replace("%", "", StringComparison.Ordinal), mostDecimals: 3, mayGroup: false) is [var only] ? only : null;

    /// <summary>A reading of a quantity or a unit price as text that can be read in one way only: "1.8990" and "1899".</summary>
    public static string Certain(decimal reading) => reading == decimal.Truncate(reading) ? reading.ToString("0", CultureInfo.InvariantCulture) : reading.ToString("0.0000", CultureInfo.InvariantCulture);

    private static bool IsCurrencySign(char c) => c is '€' or '$' or '£' or '¥';

    /// <summary>How many characters at the start are a currency sign, or a word of at most four letters such as "SEK", "kr" or "Fr." before a space.</summary>
    private static int WordInFront(string text)
    {
        if (text.Length > 0 && IsCurrencySign(text[0]))
        {
            return 1;
        }

        var letters = text.TakeWhile(char.IsLetter).Count();

        if (letters is 0 or > 4)
        {
            return 0;
        }

        return text.Length > letters + 1 && text[letters] == '.' && text[letters + 1] == ' ' ? letters + 1 : letters;
    }

    /// <summary>How many characters at the end are a currency sign, or a word of at most four letters with or without a dot, such as "EUR", "kr." or the "kg" of a quantity.</summary>
    private static int WordBehind(string text)
    {
        if (text.Length > 0 && IsCurrencySign(text[^1]))
        {
            return 1;
        }

        var dot = text.Length > 1 && text[^1] == '.' && char.IsLetter(text[^2]) ? 1 : 0;
        var letters = text[..^dot].Reverse().TakeWhile(char.IsLetter).Count();
        return letters is 0 or > 4 ? 0 : letters + dot;
    }

    private static IReadOnlyList<decimal> Read(string? printed, int mostDecimals, bool mayGroup)
    {
        if (string.IsNullOrWhiteSpace(printed))
        {
            return [];
        }

        // Every kind of space is a space, and every kind of dash a minus
        var text = new string([.. printed.Select(c => char.IsWhiteSpace(c) ? ' ' : c is '−' or '–' or '—' ? '-' : c is '’' ? '\'' : c)]).Trim();
        var isNegative = false;

        if (text.Length > 2 && text[0] == '(' && text[^1] == ')')
        {
            (isNegative, text) = (true, text[1..^1].Trim());
        }

        // In front: a minus and a currency, each once, in either order ("-€5", "€ -5,00", "SEK -200.00")
        for (var (hasSign, hasWord) = (false, false); ;)
        {
            if (!hasSign && text.StartsWith('-'))
            {
                (hasSign, isNegative, text) = (true, true, text[1..].TrimStart());
            }
            else if (!hasWord && WordInFront(text) is > 0 and var length)
            {
                (hasWord, text) = (true, text[length..].TrimStart());
            }
            else
            {
                break;
            }
        }

        var hasNoCents = false;

        // Behind: a currency, and a dash. A dash straight after a comma, a dot or a colon says "no cents" ("125,-", "125:-"); any other dash is a minus ("3,00-")
        for (var (hasDash, hasWord) = (false, false); ;)
        {
            if (!hasWord && WordBehind(text) is > 0 and var length)
            {
                (hasWord, text) = (true, text[..^length].TrimEnd());
            }
            else if (!hasDash && text.EndsWith('-'))
            {
                hasDash = true;
                var body = text.TrimEnd('-');

                if (body.Length > 0 && body[^1] is ',' or '.' or ':')
                {
                    (hasNoCents, text) = (true, body[..^1]);
                }
                else if (text.Length - body.Length == 1)
                {
                    (isNegative, text) = (true, body.TrimEnd());
                }
                else
                {
                    return [];
                }
            }
            else
            {
                break;
            }
        }

        // What is left is digits and the marks between them, or it is not one number: "2 x 12.50", "1O.50" and "12 kr 50" are none
        var groups = new List<string>();
        var marks = new List<char>();
        var group = new StringBuilder();

        foreach (var c in text)
        {
            if (c is >= '0' and <= '9')
            {
                group.Append(c);
            }
            else if (c is '.' or ',' or ' ' or '\'' or ':')
            {
                groups.Add(group.ToString());
                marks.Add(c);
                group.Clear();
            }
            else
            {
                return [];
            }
        }

        groups.Add(group.ToString());

        // "12." is twelve
        if (!hasNoCents && marks.Count > 0 && marks[^1] is '.' or ',' && groups[^1].Length == 0)
        {
            groups.RemoveAt(groups.Count - 1);
            marks.RemoveAt(marks.Count - 1);
        }

        var digits = string.Concat(groups);

        if (digits.Length is 0 or > 12 || groups.Skip(1).Any(g => g.Length == 0))
        {
            return [];
        }

        var whole = decimal.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        var readings = new List<decimal>();

        // Marks that divide thousands are all the same mark, with one to three digits before the first and three after each
        bool AreThousands(int count) => count == 0
            || (mayGroup && marks.Take(count).All(m => m == marks[0] && m != ':') && groups[0].Length is >= 1 and <= 3 && groups[0][0] != '0' && groups.Skip(1).Take(count).All(g => g.Length == 3));

        if (marks.Count == 0)
        {
            readings.Add(whole);
        }
        else
        {
            var last = marks[^1];
            var after = groups[^1].Length;
            var isDecimalMark = !hasNoCents && last is '.' or ',' or ':' && marks.Count(m => m == last) == 1 && (last == ':' ? after == 2 && mostDecimals >= 2 : after >= 1 && after <= mostDecimals);

            // With a decimal mark: "12,5", ".50", "1 234,50". The marks before it divide thousands
            if (isDecimalMark && (marks.Count == 1 ? groups[0].Length <= 12 : groups[0].Length > 0 && AreThousands(marks.Count - 1)))
            {
                var value = whole;

                for (var i = 0; i < after; i++)
                {
                    value /= 10m;
                }

                readings.Add(value);
            }

            // Without one: "1.234.567", "1 234", and "1,234" where a price has no thousandths
            if (AreThousands(marks.Count) && last != ':')
            {
                readings.Add(whole);
            }
        }

        return [.. readings.Where(r => r <= Largest).Select(r => isNegative ? -r : r)];
    }

    /// <summary>Writes an amount with the currency's decimals and a dot, the same on every machine: "1234.50".</summary>
    public static string Plain(decimal amount, string currency = "EUR") => Round(amount, currency).ToString(Decimals(currency) == 0 ? "0" : "0.00", CultureInfo.InvariantCulture);

    /// <summary>Writes an amount for a person: "1 234.50".</summary>
    public static string Show(decimal amount, string currency = "EUR")
    {
        var plain = Plain(Math.Abs(amount), currency);
        var dot = plain.IndexOf('.', StringComparison.Ordinal);
        var whole = dot < 0 ? plain : plain[..dot];
        var grouped = new StringBuilder();

        for (var i = 0; i < whole.Length; i++)
        {
            if (i > 0 && (whole.Length - i) % 3 == 0)
            {
                // A thin, non-breaking space
                grouped.Append('\u202F');
            }

            grouped.Append(whole[i]);
        }

        return (Round(amount, currency) < 0 ? "-" : "") + grouped + (dot < 0 ? "" : plain[dot..]);
    }

    /// <summary>Writes a unit price with the decimals it has, and at least two: 12.50, 1.899.</summary>
    public static string Price(decimal price) => price.ToString("0.00##", CultureInfo.InvariantCulture);

    /// <summary>Writes a rate or a quantity without needless zeros: 25, 25.5, 0.455.</summary>
    public static string Bare(decimal number) => number.ToString("0.####", CultureInfo.InvariantCulture);
}
