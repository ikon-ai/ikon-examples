/// <summary>What may be shown to other people.</summary>
public static class Words
{
    /// <summary>What a piece is called when no name of its own can be used.</summary>
    public const string PlainName = "Untitled";

    public const int LongestName = 24;
    public const int LongestLine = 110;
    public const int LongestWish = 240;

    // People are called by the colour of their hands, so nobody types a name
    private static readonly (string Name, string Hex)[] People =
    [
        ("Aqua", "#4FE3D2"), ("Pink", "#FF6FB5"), ("Lemon", "#FFE45C"), ("Violet", "#B49BFF"),
        ("Lime", "#A6EB5F"), ("Sky", "#6CBBFF"), ("Coral", "#FF8E72"), ("Pearl", "#FFF4E0"),
    ];

    public static int Colors => People.Length;

    public static string NameOf(int color) => People[((color % People.Length) + People.Length) % People.Length].Name;

    public static string HexOf(int color) => People[((color % People.Length) + People.Length) % People.Length].Hex;

    /// <returns>The name of a piece as it may be shown once it has been checked, or null when it can't be a name.</returns>
    public static string? CleanName(string? name)
    {
        var plain = Regex.Replace(new string([.. (name ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'')]), @"\s+", " ").Trim();
        plain = plain.Length > LongestName ? plain[..LongestName].TrimEnd() : plain;
        return plain.Any(char.IsLetter) ? plain : null;
    }

    /// <returns>A line that Wick says, or a guess, as it may be shown once it has been checked. Null when it can't be one.</returns>
    public static string? CleanLine(string? line)
    {
        var plain = Regex.Replace(line ?? "", @"\s+", " ").Trim();
        return plain.Length is > 0 and <= LongestLine && !plain.Contains('<') && !plain.Contains("http", StringComparison.OrdinalIgnoreCase) ? plain : null;
    }

    /// <param name="scores">What a safety model found, 0 to 1 for each kind.</param>
    public static bool IsForAllAges(IEnumerable<(string Kind, double Score)> scores) => scores.All(s => s.Score < Limit(s.Kind));

    // Glass is fired, blown, cut and smashed, so threats have to be meant before they count
    private static double Limit(string kind) =>
        kind.StartsWith("sexual", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("hate", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("self", StringComparison.OrdinalIgnoreCase) ? 0.25 : 0.75;
}
