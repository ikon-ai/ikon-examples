/// <summary>The languages the narrator can speak. Plans can be in any language.</summary>
public static class Languages
{
    /// <param name="Code">As in a browser's locale and in situations.json.</param>
    public sealed record Language(string Code, string Name, string Own);

    public static IReadOnlyList<Language> All { get; } =
    [
        new("en", "English", "English"),
        new("de", "German", "Deutsch"),
        new("es", "Spanish", "Español"),
        new("et", "Estonian", "Eesti"),
        new("fi", "Finnish", "Suomi"),
        new("fr", "French", "Français"),
        new("it", "Italian", "Italiano"),
        new("ja", "Japanese", "日本語"),
        new("nl", "Dutch", "Nederlands"),
        new("pl", "Polish", "Polski"),
        new("pt", "Portuguese", "Português"),
        new("sv", "Swedish", "Svenska"),
    ];

    public static Language Find(string code) => All.FirstOrDefault(l => l.Code == code) ?? All[0];

    /// <summary>The language of a browser with this locale, such as "fi-FI". English when the narrator doesn't speak it.</summary>
    public static Language OfLocale(string locale) => Find(locale.Split('-', '_')[0].ToLowerInvariant());
}
