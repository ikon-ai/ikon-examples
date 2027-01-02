/// <param name="Code">The code that the recognizer and the voices take, and that names the file in private/languages.</param>
/// <param name="Name">The language's name in the language itself.</param>
/// <param name="English">Its name in English, for the AI.</param>
/// <param name="IsJoined">Written without spaces between the words.</param>
public sealed record Language(string Code, string Name, string English, bool IsJoined = false);

/// <summary>The languages a coach can choose. One without a file in private/languages gets its words from an AI, once for everybody.</summary>
public static class Languages
{
    public static IReadOnlyList<Language> All { get; } =
    [
        new("en", "English", "English"), new("ar", "العربية", "Arabic"), new("cs", "Čeština", "Czech"), new("da", "Dansk", "Danish"), new("de", "Deutsch", "German"),
        new("el", "Ελληνικά", "Greek"), new("es", "Español", "Spanish"), new("et", "Eesti", "Estonian"), new("fi", "Suomi", "Finnish"), new("fr", "Français", "French"),
        new("hi", "हिन्दी", "Hindi"), new("hu", "Magyar", "Hungarian"), new("id", "Bahasa Indonesia", "Indonesian"), new("it", "Italiano", "Italian"),
        new("ja", "日本語", "Japanese", IsJoined: true), new("ko", "한국어", "Korean"), new("nl", "Nederlands", "Dutch"), new("no", "Norsk", "Norwegian"), new("pl", "Polski", "Polish"),
        new("pt", "Português", "Portuguese"), new("ro", "Română", "Romanian"), new("sk", "Slovenčina", "Slovak"), new("sv", "Svenska", "Swedish"), new("tr", "Türkçe", "Turkish"),
        new("uk", "Українська", "Ukrainian"), new("vi", "Tiếng Việt", "Vietnamese"), new("zh", "中文", "Chinese", IsJoined: true),
    ];

    public static Language Of(string? code) => All.FirstOrDefault(l => l.Code == code) ?? All[0];

    /// <summary>The language for a browser's locale, such as "fi-FI".</summary>
    public static Language ForLocale(string? locale) => (locale ?? "").Split('-', '_')[0].ToLowerInvariant() switch
    {
        "nb" or "nn" => Of("no"),
        var code => Of(code),
    };
}
