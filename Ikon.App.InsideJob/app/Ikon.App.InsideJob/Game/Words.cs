/// <summary>Words that people and the AI write.</summary>
public static partial class Words
{
    public const int LongestName = 14;
    public const int LongestWish = 160;

    /// <summary>One line of plain text, cut to length without breaking a character in two.</summary>
    public static string Clean(string? text, int most)
    {
        text = Gaps().Replace(new string([.. (text ?? "").Select(c => char.IsControl(c) ? ' ' : c)]), " ").Trim();
        return text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)].TrimEnd();
    }

    /// <summary>The beginning of a line, up to the last whole word that fits.</summary>
    public static string Beginning(string text, int most) =>
        text.Length <= most ? text : text.LastIndexOf(' ', most) is > 0 and var end ? text[..end].TrimEnd(',', ';', ':', '-', ' ') : Clean(text, most);

    /// <summary>As many whole sentences as fit, or the beginning of the first one.</summary>
    public static string Sentences(string? text, int most)
    {
        var all = Clean(text, int.MaxValue);

        if (all.Length <= most)
        {
            return all;
        }

        var end = all.LastIndexOfAny(['.', '!', '?'], most - 1);
        return end > 0 ? all[..(end + 1)] : Beginning(all, most);
    }

    /// <summary>Whether everybody may see something, from the scores (0 to 1) of a moderation model. A caper talks of theft and break-ins, so those have looser limits than the rest.</summary>
    public static bool IsForAllAges(IEnumerable<(string Category, double Score)> scores) => scores.All(s => s.Score < s.Category switch
    {
        "illicit" => 0.8,
        "violence" => 0.6,
        "self-harm" or "self-harm/intent" or "self-harm/instructions" or "violence/graphic" => 0.45,
        _ => 0.35,
    });

    [GeneratedRegex(@"\s+")]
    private static partial Regex Gaps();
}
