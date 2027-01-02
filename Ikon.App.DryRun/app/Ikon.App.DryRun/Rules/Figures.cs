/// <summary>A number somebody said, and where in their words it stood.</summary>
/// <param name="Value">The number itself.</param>
/// <param name="Index">The place of its first token among the tokens of the text.</param>
/// <param name="End">The place of the first token after it.</param>
/// <param name="Next">The word that follows it, in lower case, or nothing.</param>
/// <param name="Before">The token before it, in lower case, or nothing.</param>
/// <param name="IsWritten">Said in digits. A number in words is a figure only when it is large or a unit follows it.</param>
public readonly record struct Figure(decimal Value, int Index, string Next, string Before, bool IsWritten, int End = 0);

/// <summary>
/// Reads the numbers out of English text, in digits ("46", "1,200", "4.5") and in words ("forty-six", "a hundred and twenty", "four point five", "six and a half", "half a percent").
/// A comma, a full stop or any other mark ends a number, so "five, six" is two numbers and never eleven.
/// </summary>
public static partial class Figures
{
    private static readonly Dictionary<string, int> Units = new(StringComparer.Ordinal)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9,
        ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
    };

    private static readonly Dictionary<string, int> Tens = new(StringComparer.Ordinal)
    {
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
    };

    // A word, a number in digits with its separators, or one mark. An apostrophe stays inside its word
    [GeneratedRegex(@"\d+(?:[.,]\d+)*|[\p{L}]+(?:['’][\p{L}]+)*|[^\s\p{L}\d]")]
    private static partial Regex Token();

    /// <summary>The words, numbers and marks of a text, in lower case. A hyphen between words is dropped, so "forty-six" is two words.</summary>
    public static List<string> Tokens(string text) => [.. Token().Matches(text).Select(m => m.Value.ToLowerInvariant().Replace('’', '\'')).Where(t => t != "-")];

    public static bool IsWord(string token) => token.Length > 0 && char.IsLetter(token[0]);

    /// <summary>Every number in the text, in the order it was said.</summary>
    public static List<Figure> In(string text)
    {
        var tokens = Tokens(text);
        var found = new List<Figure>();
        var i = 0;

        while (i < tokens.Count)
        {
            var start = i;
            decimal? value = null;
            var isWritten = false;

            if (char.IsDigit(tokens[i][0]))
            {
                value = Digits(tokens[i]);
                isWritten = true;
                i++;

                // "2 thousand", "3 million"
                if (value != null && i < tokens.Count && Scale(tokens[i]) is { } scale)
                {
                    value *= scale;
                    i++;
                }
            }
            else if (Spoken(tokens, ref i) is { } spoken)
            {
                value = spoken;
            }
            else if (tokens[i] == "half" && i + 2 < tokens.Count && tokens[i + 1] is "a" or "of" && tokens[i + 2] is "percent" or "point" or "%")
            {
                // "half a percent"
                value = 0.5m;
                i += 2;
            }

            // "six and a half", "6 and a half", "6½"
            if (value != null && value == decimal.Truncate(value.Value))
            {
                if (i + 2 < tokens.Count && tokens[i] == "and" && tokens[i + 1] == "a" && tokens[i + 2] == "half")
                {
                    value += 0.5m;
                    i += 3;
                }
                else if (i < tokens.Count && tokens[i] == "½")
                {
                    value += 0.5m;
                    i++;
                }
            }

            if (value == null)
            {
                i = Math.Max(i, start + 1);
                continue;
            }

            found.Add(new Figure(value.Value, start, i < tokens.Count ? tokens[i] : "", start > 0 ? tokens[start - 1] : "", isWritten, i));
        }

        return found;
    }

    /// <summary>"1,200" is 1200, "4.5" and "4,5" are four and a half, "1.200.000" is 1200000.</summary>
    private static decimal? Digits(string token)
    {
        var groups = token.Split('.', ',');

        if (groups.Length == 1)
        {
            return decimal.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var whole) ? whole : null;
        }

        // Groups of three after a first group that is not "0" are thousands. Anything else has one separator and is a decimal
        var isThousands = groups[0].Length is >= 1 and <= 3 && groups[0] != "0" && groups.Skip(1).All(g => g.Length == 3);

        if (isThousands)
        {
            return decimal.TryParse(string.Concat(groups), NumberStyles.None, CultureInfo.InvariantCulture, out var joined) ? joined : null;
        }

        if (groups.Length == 2)
        {
            return decimal.TryParse($"{groups[0]}.{groups[1]}", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parts) ? parts : null;
        }

        return null;
    }

    private static decimal? Scale(string token) => token switch
    {
        "hundred" => 100m,
        "thousand" or "k" => 1000m,
        "million" => 1_000_000m,
        _ => null,
    };

    /// <summary>A number in words that begins at <paramref name="i"/>, or null. Leaves <paramref name="i"/> after it.</summary>
    private static decimal? Spoken(List<string> tokens, ref int i)
    {
        var at = i;
        decimal total = 0;
        decimal? group = null;

        // "a hundred", "a thousand": the article counts as one only before a scale
        if (tokens[at] is "a" or "an" && at + 1 < tokens.Count && Scale(tokens[at + 1]) != null)
        {
            group = 1;
            at++;
        }
        else if (Small(tokens, ref at) is { } first)
        {
            group = first;
        }
        else
        {
            return null;
        }

        while (at < tokens.Count)
        {
            if (Scale(tokens[at]) is { } scale && tokens[at] != "k")
            {
                if (scale == 100m)
                {
                    group = (group ?? 1) * 100m;
                    at++;

                    // "a hundred and twenty", "two hundred five"
                    var after = at < tokens.Count && tokens[at] == "and" ? at + 1 : at;

                    if (after < tokens.Count && Small(tokens, ref after) is { } rest)
                    {
                        group += rest;
                        at = after;
                    }

                    continue;
                }

                total += (group ?? 1) * scale;
                group = null;
                at++;

                var next = at < tokens.Count && tokens[at] == "and" ? at + 1 : at;

                if (next < tokens.Count && Small(tokens, ref next) is { } more)
                {
                    group = more;
                    at = next;
                    continue;
                }

                break;
            }

            break;
        }

        var value = total + (group ?? 0);

        // "four point five"
        if (at + 1 < tokens.Count && tokens[at] == "point" && Units.TryGetValue(tokens[at + 1], out var tenth) && tenth < 10)
        {
            var digits = new StringBuilder();
            var d = at + 1;

            while (d < tokens.Count && Units.TryGetValue(tokens[d], out var digit) && digit < 10)
            {
                digits.Append(digit);
                d++;
            }

            value += decimal.Parse($"0.{digits}", CultureInfo.InvariantCulture);
            at = d;
        }

        i = at;
        return value;
    }

    /// <summary>A number below a hundred in words: a unit, or tens and then a unit. Two units in a row are two numbers.</summary>
    private static decimal? Small(List<string> tokens, ref int at)
    {
        if (Tens.TryGetValue(tokens[at], out var tens))
        {
            at++;

            if (at < tokens.Count && Units.TryGetValue(tokens[at], out var unit) && unit is > 0 and < 10)
            {
                at++;
                return tens + unit;
            }

            return tens;
        }

        if (Units.TryGetValue(tokens[at], out var small))
        {
            at++;
            return small;
        }

        return null;
    }

    /// <summary>A number as the app writes it: no decimals when it has none, and never with a machine's own separators.</summary>
    public static string Plain(decimal value) => value == decimal.Truncate(value) ? decimal.Truncate(value).ToString("0", CultureInfo.InvariantCulture) : value.ToString("0.#", CultureInfo.InvariantCulture);
}
