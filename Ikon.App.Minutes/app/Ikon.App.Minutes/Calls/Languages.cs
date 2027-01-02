/// <param name="Code">The code of the language, as it is kept in a call.</param>
/// <param name="Name">The language's name in the language itself.</param>
/// <param name="English">The language's name in English, used in prompts.</param>
public sealed record Language(string Code, string Name, string English);

/// <summary>The languages of a call: those that the recognizer hears and the voice speaks.</summary>
public static class Languages
{
    public const string Fallback = "en";

    public static IReadOnlyList<Language> All { get; } =
    [
        new("ar", "العربية", "Arabic"),
        new("id", "Bahasa Indonesia", "Indonesian"),
        new("ms", "Bahasa Melayu", "Malay"),
        new("bg", "Български", "Bulgarian"),
        new("cs", "Čeština", "Czech"),
        new("da", "Dansk", "Danish"),
        new("de", "Deutsch", "German"),
        new("el", "Ελληνικά", "Greek"),
        new("en", "English", "English"),
        new("es", "Español", "Spanish"),
        new("fil", "Filipino", "Filipino"),
        new("fr", "Français", "French"),
        new("hr", "Hrvatski", "Croatian"),
        new("it", "Italiano", "Italian"),
        new("hu", "Magyar", "Hungarian"),
        new("nl", "Nederlands", "Dutch"),
        new("no", "Norsk", "Norwegian Bokmål"),
        new("pl", "Polski", "Polish"),
        new("pt", "Português", "Portuguese"),
        new("ro", "Română", "Romanian"),
        new("ru", "Русский", "Russian"),
        new("sk", "Slovenčina", "Slovak"),
        new("fi", "Suomi", "Finnish"),
        new("sv", "Svenska", "Swedish"),
        new("vi", "Tiếng Việt", "Vietnamese"),
        new("tr", "Türkçe", "Turkish"),
        new("uk", "Українська", "Ukrainian"),
        new("hi", "हिन्दी", "Hindi"),
        new("ta", "தமிழ்", "Tamil"),
        new("zh", "中文", "Mandarin Chinese in simplified characters"),
        new("ja", "日本語", "Japanese"),
        new("ko", "한국어", "Korean"),
    ];

    public static Language Of(string code) => All.FirstOrDefault(l => l.Code == code) ?? All.First(l => l.Code == Fallback);

    /// <summary>The code that the recognizer has for a language.</summary>
    public static string ForEars(string code) => Of(code).Code is var known && known == "fil" ? "tl" : known;

    /// <summary>The language for a browser's locale, such as "fi-FI" or "nb-NO".</summary>
    public static Language ForLocale(string? locale)
    {
        var code = (locale ?? "").Split('-', '_')[0].ToLowerInvariant();
        return Of(code switch
        {
            "nb" or "nn" => "no",
            "tl" => "fil",
            _ => code,
        });
    }
}
