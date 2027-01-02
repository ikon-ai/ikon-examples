/// <summary>Card numbers never stay in text. A model is told not to copy one, and this masks any that it copied all the same, in words and in figures, before the text is kept or shown.</summary>
public static partial class Masking
{
    // Digits in groups that are divided by single spaces, dashes or dots: "4111 1111 1111 1111 12", "4111.1111.1111.1111", "5500005555555559"
    [GeneratedRegex(@"\d+(?:[ .\-]\d+)*")]
    private static partial Regex Digits();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Group();

    /// <summary>
    /// Replaces every card number in the text with dots and its last four digits. A card number is 13 to 19 digits that pass the check card numbers pass (<see cref="IsCardNumber"/>).
    /// Other digits may stand beside it, such as an expiry date after it or a till's number before it: every stretch of whole groups is tried, the longest first.
    /// A number that is not a card's can pass the check by chance and is then masked too.
    /// </summary>
    /// <param name="isSellerNumber">The text is a seller's VAT or company number. A French company number has 14 digits and passes the same check by design, so 14 digits are masked here only when they begin as a 14-digit card does (30, 36 or 38).</param>
    public static string Mask(string text, bool isSellerNumber = false) => Digits().Replace(text, found =>
    {
        var groups = Group().Matches(found.Value);
        var masked = new StringBuilder();
        var from = 0;

        for (var first = 0; first < groups.Count; first++)
        {
            for (var last = groups.Count - 1; last >= first; last--)
            {
                var digits = string.Concat(groups.Skip(first).Take(last - first + 1).Select(g => g.Value));

                if (!IsCardNumber(digits) || (isSellerNumber && digits.Length == 14 && digits[..2] is not ("30" or "36" or "38")))
                {
                    continue;
                }

                masked.Append(found.Value, from, groups[first].Index - from).Append("•••• ").Append(digits, digits.Length - 4, 4);
                from = groups[last].Index + groups[last].Length;
                first = last;
                break;
            }
        }

        return masked.Append(found.Value, from, found.Value.Length - from).ToString();
    });

    /// <summary>Whether the text has a card number in it.</summary>
    public static bool Holds(string? text, bool isSellerNumber = false) => text is { Length: > 0 } && Mask(text, isSellerNumber) != text;

    /// <summary>The Luhn check: from the right, every second digit is doubled, and the digits of everything add up to a multiple of ten.</summary>
    public static bool IsCardNumber(string digits)
    {
        if (digits.Length is < 13 or > 19 || !digits.All(char.IsAsciiDigit) || digits.All(d => d == '0'))
        {
            return false;
        }

        var sum = 0;

        for (var i = 0; i < digits.Length; i++)
        {
            var digit = digits[^(i + 1)] - '0';

            if (i % 2 == 1)
            {
                digit *= 2;
                digit = digit > 9 ? digit - 9 : digit;
            }

            sum += digit;
        }

        return sum % 10 == 0;
    }
}
