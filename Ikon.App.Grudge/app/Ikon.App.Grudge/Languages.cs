/// <param name="Code">The code that the voice takes and that names the file in private/phrases.</param>
/// <param name="English">Its name in English, for the AI.</param>
public sealed record Language(string Code, string English);

/// <summary>The languages the boss speaks. To add one, add it here and write its phrases.</summary>
public static class Languages
{
    public static IReadOnlyList<Language> All { get; } =
    [
        new("en", "English"), new("de", "German"), new("es", "Spanish"), new("fr", "French"),
        new("it", "Italian"), new("pt", "Brazilian Portuguese"), new("fi", "Finnish"), new("sv", "Swedish"),
    ];

    /// <summary>The language for a browser's locale, such as "fi-FI".</summary>
    public static Language ForLocale(string? locale)
    {
        var code = (locale ?? "").Split('-', '_')[0].ToLowerInvariant();
        return All.FirstOrDefault(l => l.Code == code) ?? All[0];
    }
}
