/// <summary>The colours of the aeroplanes, and what a pilot is called on the radio before they choose a name.</summary>
public static class Callsign
{
    public const int LongestName = 18;

    // The same order as PLANE_COLORS in frontend-node/src/lib/contrail/look.ts
    private static readonly string[] Colors = ["Red", "Blue", "Yellow", "Green", "Pink", "White", "Orange", "Teal", "Violet", "Mint", "Cherry", "Silver"];
    private static readonly string[] Birds = ["Finch", "Plover", "Wagtail", "Sparrow", "Heron", "Puffin", "Swift", "Lark", "Robin", "Curlew", "Gull", "Bunting"];

    public static int Count => Colors.Length;

    /// <summary>A colour that nobody has, or the one that the fewest have.</summary>
    public static int FreeColor(IEnumerable<int> taken)
    {
        var used = taken.GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
        return Enumerable.Range(0, Colors.Length).MinBy(c => used.GetValueOrDefault(c));
    }

    public static string For(int color, int number) => $"{Colors[color % Colors.Length]} {Birds[Math.Abs(number) % Birds.Length]}";

    /// <summary>One line of letters and digits, or "" when nothing is left.</summary>
    public static string Clean(string? name)
    {
        var kept = new string([.. (name ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'')]);
        kept = Regex.Replace(kept, @"\s+", " ").Trim();
        return kept.Length > LongestName ? kept[..LongestName].Trim() : kept;
    }
}
