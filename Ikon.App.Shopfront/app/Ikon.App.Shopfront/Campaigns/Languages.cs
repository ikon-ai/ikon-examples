/// <summary>The languages a campaign can be written in.</summary>
public static class Languages
{
    /// <param name="Code">As in a browser's locale.</param>
    public sealed record Language(string Code, string Name, string Own);

    /// <summary>More than these would make a wall that nobody reads through.</summary>
    public const int MostInCampaign = 6;

    public static IReadOnlyList<Language> All { get; } =
    [
        new("en", "English", "English"),
        new("cs", "Czech", "Čeština"),
        new("da", "Danish", "Dansk"),
        new("de", "German", "Deutsch"),
        new("es", "Spanish", "Español"),
        new("et", "Estonian", "Eesti"),
        new("fi", "Finnish", "Suomi"),
        new("fr", "French", "Français"),
        new("is", "Icelandic", "Íslenska"),
        new("it", "Italian", "Italiano"),
        new("lt", "Lithuanian", "Lietuvių"),
        new("lv", "Latvian", "Latviešu"),
        new("nl", "Dutch", "Nederlands"),
        new("no", "Norwegian", "Norsk"),
        new("pl", "Polish", "Polski"),
        new("pt", "Portuguese", "Português"),
        new("sv", "Swedish", "Svenska"),
    ];

    public static Language Find(string code) => All.FirstOrDefault(l => l.Code == code) ?? All[0];

    /// <summary>The language with this code or English name. Null for one the typefaces have no letters for.</summary>
    public static Language? Read(string text) =>
        All.FirstOrDefault(l => l.Code.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase) || l.Name.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase));

    public static Language OfLocale(string locale) => Find(locale.Split('-', '_')[0].ToLowerInvariant() is "nb" or "nn" ? "no" : locale.Split('-', '_')[0].ToLowerInvariant());
}
