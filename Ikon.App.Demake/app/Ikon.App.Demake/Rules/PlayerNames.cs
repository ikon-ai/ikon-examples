namespace Ikon.App.Demake;

/// <summary>The name a player brings in the link, as the console can show it.</summary>
internal static class PlayerNames
{
    /// <summary>What fits beside a score on the tube.</summary>
    public const int Longest = 8;

    /// <summary>What a seat is called when its player has no name that everybody may read.</summary>
    public static string Seat(int pad) => $"P{pad + 1}";

    /// <summary>The letters and digits of what somebody typed, in capitals. Empty when nothing is left.</summary>
    public static string Clean(string? typed)
    {
        var kept = new StringBuilder();

        foreach (var letter in (typed ?? "").Trim())
        {
            if (kept.Length == Longest)
            {
                break;
            }

            // The console's font has only these characters. A name with none of them ends up empty, and the player gets the seat's name
            if (letter is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                kept.Append(char.ToUpperInvariant(letter));
            }
        }

        // A player named P2 could be taken for the player on pad 2
        return kept.Length == 2 && kept[0] == 'P' && kept[1] is >= '1' and <= '4' ? "" : kept.ToString();
    }
}
