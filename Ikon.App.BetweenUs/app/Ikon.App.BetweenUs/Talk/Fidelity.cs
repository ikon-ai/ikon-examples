/// <summary>What a second reading by a model found when it compared a line with its translation. Each is true only when the reader was sure.</summary>
public sealed class Reading
{
    [System.ComponentModel.Description("True only when the translation says no, not and never exactly where the line does: nothing is denied that the line affirms, and nothing affirmed that the line denies")]
    public bool SameNegation { get; set; }

    [System.ComponentModel.Description("True only when every name in the line (a person, a place, a medicine, a company, a product) is in the translation and no other name was put in")]
    public bool SameNames { get; set; }

    [System.ComponentModel.Description("True only when every number, amount, dose, time and date of the line, written in digits or in words, has the same value in the translation and belongs to the same thing there, and none was added")]
    public bool SameNumbers { get; set; }
}

/// <summary>
/// What code can prove about a translation without knowing either language: that every number of the line is still in it, and that it is
/// about as long as the line. A model wrote the translation, and one that drops a dose or adds a sentence must not be spoken.
/// </summary>
public static class Fidelity
{
    // A line and its translation differ in length by language, but not without limit. Measured in units in which a character of Chinese,
    // Japanese or Korean counts as three, real translations between the app's languages stay well inside these
    public const double LongestRatio = 4;
    public const double ShortestRatio = 0.2;
    private const int Slack = 24;

    // A short line may become a single word, so only a long line can be found to have lost most of itself
    private const int SlackWhenShort = 8;

    /// <returns>The key of the words that say what is wrong, or null when the translation may be passed on.</returns>
    public static string? WhyNot(string original, string? translation)
    {
        if (string.IsNullOrWhiteSpace(translation))
        {
            return "untranslated";
        }

        // "2nd floor" may rightly become "second floor" in another language, so an English ordinal is not held to its digits
        var (said, put) = (Numbers(Regex.Replace(original, @"\d+(?=(st|nd|rd|th)\b)", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)), Numbers(translation));

        foreach (var number in said.Distinct())
        {
            if (said.Count(n => n == number) > put.Count(n => n == number))
            {
                return "numbers";
            }
        }

        var (from, to) = (Weight(original), Weight(translation));
        return to > from * LongestRatio + Slack || to + SlackWhenShort < from * ShortestRatio ? "untranslated" : null;
    }

    /// <summary>What the second reading means for a translation. A reading that could not be had, or that doubts anything, stops the line.</summary>
    /// <returns>The key of the words that say what is wrong, or null when the translation may be passed on.</returns>
    public static string? WhyNot(Reading? reading) =>
        reading == null ? "unchecked"
        : !reading.SameNumbers ? "numbers"
        : !reading.SameNegation || !reading.SameNames ? "untranslated"
        : null;

    /// <summary>Every run of digits in a text, whatever script the digits are written in, without zeros in front.</summary>
    public static IReadOnlyList<string> Numbers(string text)
    {
        var numbers = new List<string>();
        var run = new StringBuilder();

        foreach (var c in text)
        {
            if (char.IsDigit(c))
            {
                run.Append((char)('0' + (int)char.GetNumericValue(c)));
                continue;
            }

            Close();
        }

        Close();
        return numbers;

        // "08" and "8" are the same number, written as one language or another writes the hour
        void Close()
        {
            if (run.Length > 0)
            {
                numbers.Add(run.ToString().TrimStart('0') is { Length: > 0 } number ? number : "0");
                run.Clear();
            }
        }
    }

    private static int Weight(string text) => text.Sum(c => char.IsWhiteSpace(c) ? 0 : IsWide(c) ? 3 : 1);

    private static bool IsWide(char c) => c is (>= '\u3040' and <= '\u30FF') or (>= '\u3400' and <= '\u9FFF') or (>= '\uAC00' and <= '\uD7AF');
}
