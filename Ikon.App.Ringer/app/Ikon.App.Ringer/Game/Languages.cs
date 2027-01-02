/// <summary>The languages of the ready questions and of the Ringer's voice. People can answer in any language.</summary>
public static class Languages
{
    /// <param name="Code">As in a browser's locale and in questions.json and lines.json.</param>
    public sealed record Language(string Code, string Own);

    public static IReadOnlyList<Language> All { get; } =
    [
        new("en", "English"),
        new("de", "Deutsch"),
        new("es", "Español"),
        new("et", "Eesti"),
        new("fi", "Suomi"),
        new("fr", "Français"),
        new("it", "Italiano"),
        new("ja", "日本語"),
        new("nl", "Nederlands"),
        new("pl", "Polski"),
        new("pt", "Português"),
        new("sv", "Svenska"),
    ];

    public static Language Find(string code) => All.FirstOrDefault(l => l.Code == code) ?? All[0];

    /// <summary>The language of a browser with this locale, such as "fi-FI". English when the Ringer doesn't speak it.</summary>
    public static Language OfLocale(string locale) => Find(locale.Split('-', '_')[0].ToLowerInvariant());
}
