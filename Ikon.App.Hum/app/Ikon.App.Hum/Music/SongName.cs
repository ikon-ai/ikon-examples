/// <summary>Names that people give their songs.</summary>
public static class SongName
{
    public const int Longest = 40;

    /// <summary>The name of a song that has none, or whose name nobody has checked.</summary>
    public const string Ready = "My tune";

    public static string Clean(string? name)
    {
        var text = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length == 0 ? Ready : text.Length > Longest ? text[..Longest].TrimEnd() : text;
    }

    /// <summary>The name that others see. A name is shown to them only when it has passed the check.</summary>
    public static string Shown(string name, bool isChecked) => isChecked ? name : Ready;

    /// <summary>Whether everybody may read something, from the scores (0 to 1) of a moderation model.</summary>
    public static bool IsForAllAges(IEnumerable<(string Kind, double Score)> scores) => scores.All(s => s.Score < 0.4);
}
