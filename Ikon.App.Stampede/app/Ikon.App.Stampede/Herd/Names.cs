/// <summary>What a person may type as their animal's name.</summary>
public static class Names
{
    public const int Longest = 14;

    /// <returns>The name with only letters, digits, single spaces, and hyphens and apostrophes inside a word, or nothing when none are left. « and » go too, because typed text is quoted with them for the AI that reads it.</returns>
    public static string Clean(string? typed)
    {
        var kept = new StringBuilder();

        foreach (var c in (typed ?? "").Normalize(NormalizationForm.FormC))
        {
            if (char.IsLetterOrDigit(c) || (c is '-' or '\'' && kept.Length > 0 && kept[^1] != ' '))
            {
                kept.Append(c);
            }
            else if (char.IsWhiteSpace(c) && kept.Length > 0 && kept[^1] != ' ')
            {
                kept.Append(' ');
            }

            if (kept.Length >= Longest)
            {
                break;
            }
        }

        return kept.ToString().Trim(' ', '-', '\'');
    }
}
