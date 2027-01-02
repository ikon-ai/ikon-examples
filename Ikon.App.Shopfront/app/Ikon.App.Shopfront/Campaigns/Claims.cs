/// <summary>
/// Finds claims in an ad that the person never made: numbers, prices and words such as "award" or "organic" that the person didn't say and that aren't on the product.
/// A model reads the meaning as well (<see cref="Script.Checker"/>). This catches what a model lets through.
/// </summary>
public static partial class Claims
{
    // The beginnings of words, in the languages most of the ads are in. A word is fine when a source has it too
    private static readonly string[] Heavy =
    [
        "award", "certif", "organic", "handmade", "hand-made", "handcraft", "hand-craft", "homemade", "home-made", "natural", "sustainab", "eco-", "recycl", "vegan", "guarant", "warrant", "bestsell", "best-sell", "clinic", "heal", "cure", "medic",
        "waterproof", "genuine", "authentic", "patent", "review", "customers", "discount", "sale ", "sold out", "limited", "free shipping", "lifetime", "unbreakable", "non-toxic", "allerg", "sugar-free", "gluten", "number one", "no. 1", "#1", "world's",
        "palkit", "sertifi", "luomu", "käsinteh", "käsintehty", "luonnollinen", "kestävän kehityksen", "takuu", "terveel", "vedenpitäv", "aito", "alennus", "ilmainen toimitus", "kierrät",
        "ausgezeichnet", "zertifi", "bio-", "handgemacht", "handgefertigt", "nachhaltig", "garantie", "gesund", "wasserdicht", "echtes", "rabatt", "kostenlos",
        "prisbelönt", "ekologisk", "handgjord", "hållbar", "garanti", "hälsosam", "vattentät", "äkta",
        "primé", "biologique", "fait main", "durable", "étanche", "véritable", "premiado", "ecológico", "hecho a mano", "sostenible", "impermeable",
    ];

    /// <returns>The words that can't be used, or null when all is well.</returns>
    public static string? Find(string text, IEnumerable<string> sources)
    {
        var known = string.Join('\n', sources).ToLowerInvariant();
        var words = $" {text.ToLowerInvariant()} ";

        foreach (Match number in Number().Matches(words))
        {
            if (!Number().Matches(known).Any(m => m.Value == number.Value))
            {
                return number.Value;
            }
        }

        foreach (Match sign in Money().Matches(words))
        {
            if (!known.Contains(sign.Value, StringComparison.Ordinal))
            {
                return sign.Value;
            }
        }

        return Heavy.FirstOrDefault(h => Starts(words, h) && !Starts($" {known}", h))?.Trim();
    }

    /// <summary>Whether a price is one the person wrote, and not one a model made up.</summary>
    public static bool IsTold(string price, string words) =>
        Number().Matches(price) is { Count: > 0 } numbers && numbers.All(n => Number().Matches(words).Any(m => m.Value == n.Value));

    // At the beginning of a word, so that "free" in "carefree" is no claim
    private static bool Starts(string text, string word)
    {
        for (var at = text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
        {
            if (at == 0 || !char.IsLetterOrDigit(text[at - 1]))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"\d+(?:[.,]\d+)*")]
    private static partial Regex Number();

    [GeneratedRegex(@"[€$£¥%★]")]
    private static partial Regex Money();
}
