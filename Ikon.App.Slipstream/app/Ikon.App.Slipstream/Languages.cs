/// <param name="Code">The code that the voice takes and that names the file in private/phrases.</param>
/// <param name="Name">The language's name in the language itself.</param>
/// <param name="English">Its name in English, for the AI.</param>
public sealed record Language(string Code, string Name, string English);

/// <summary>The languages the commentator speaks. To add one, add it here and write its phrases.</summary>
public static class Languages
{
    public const string Fallback = "en";

    public static IReadOnlyList<Language> All { get; } =
    [
        new("en", "English", "English"),
        new("de", "Deutsch", "German"),
        new("es", "Español", "Spanish"),
        new("fr", "Français", "French"),
        new("it", "Italiano", "Italian"),
        new("pt", "Português", "Brazilian Portuguese"),
        new("fi", "Suomi", "Finnish"),
        new("sv", "Svenska", "Swedish"),
    ];

    public static Language Of(string? code) => All.FirstOrDefault(l => l.Code == code) ?? All[0];

    /// <summary>The language for a browser's locale, such as "fi-FI".</summary>
    public static Language ForLocale(string? locale) => Of((locale ?? "").Split('-', '_')[0].ToLowerInvariant());
}
