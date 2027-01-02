/// <summary>
/// Reads the numbers that are spelled out in English, because a recognizer writes "six boxes" as often as "6 boxes".
/// In the other languages the AI names the words that a number comes from.
/// </summary>
public static class SpokenNumbers
{
    private static readonly string[] Small =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen",
        "sixteen", "seventeen", "eighteen", "nineteen",
    ];

    private static readonly string[] SmallInOrder =
    [
        "", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh", "twelfth", "thirteenth", "fourteenth",
        "fifteenth", "sixteenth", "seventeenth", "eighteenth", "nineteenth",
    ];

    private static readonly string[] Tens = ["", "ten", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    /// <param name="plain">Lower case words with one space between them.</param>
    public static List<int> In(string plain)
    {
        var numbers = new List<int>();
        var thousands = 0;
        int? rest = null;

        foreach (var word in plain.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (ValueOf(word) is { } value)
            {
                if (rest is { } before && !Takes(before, value))
                {
                    End();
                }

                rest = (rest ?? 0) + value;
            }
            else if (word == "hundred")
            {
                rest = (rest is > 0 and < 100 ? rest : 1) * 100;
            }
            else if (word == "thousand")
            {
                thousands = (rest is > 0 and < 1000 ? rest.Value : 1) * 1000;
                rest = null;
            }
            else if (word != "and" || (rest is null or < 100 && thousands == 0))
            {
                End();
            }
        }

        End();
        return numbers;

        void End()
        {
            if (rest != null || thousands > 0)
            {
                numbers.Add(thousands + (rest ?? 0));
            }

            (thousands, rest) = (0, null);
        }
    }

    /// <summary>Whether a word is part of a number. "One" and "second" mostly mean something else.</summary>
    public static bool IsNumber(string word) => word.ToLowerInvariant() is var lower && lower is not ("one" or "first" or "second" or "zero") && (lower is "hundred" or "thousand" || ValueOf(lower) != null);

    /// <summary>"Twenty" takes a "five" and "two hundred" takes a "forty". Anything else begins another number.</summary>
    private static bool Takes(int before, int value) => before % 100 == 0 ? before > 0 : value is > 0 and < 10 && before % 10 == 0 && before % 100 >= 20;

    private static int? ValueOf(string word) =>
        word.Length < 3 ? null
        : Array.IndexOf(Small, word) is >= 0 and var small ? small
        : Array.IndexOf(SmallInOrder, word) is >= 0 and var order ? order
        : Array.IndexOf(Tens, word) is >= 0 and var tens ? tens * 10
        : null;
}
