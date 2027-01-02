/// <summary>The languages that the controller speaks. Some have their quick phrases in private/phrases, and the others are translated once, when somebody first speaks them, and kept.</summary>
public static class Languages
{
    public const string English = "en";

    // Each with the locale of its voice and its name for the AI. A language outside this list would cost a translation and have no voice
    private static readonly Dictionary<string, (string Voice, string Name)> All = new(StringComparer.Ordinal)
    {
        [English] = ("en-US", "English"), ["ar"] = ("ar-XA", "Arabic"), ["bg"] = ("bg-BG", "Bulgarian"), ["cs"] = ("cs-CZ", "Czech"), ["da"] = ("da-DK", "Danish"),
        ["de"] = ("de-DE", "German"), ["el"] = ("el-GR", "Greek"), ["es"] = ("es-ES", "Spanish"), ["fi"] = ("fi-FI", "Finnish"), ["fr"] = ("fr-FR", "French"),
        ["hi"] = ("hi-IN", "Hindi"), ["hr"] = ("hr-HR", "Croatian"), ["hu"] = ("hu-HU", "Hungarian"), ["id"] = ("id-ID", "Indonesian"), ["it"] = ("it-IT", "Italian"),
        ["ja"] = ("ja-JP", "Japanese"), ["ko"] = ("ko-KR", "Korean"), ["nb"] = ("nb-NO", "Norwegian"), ["nl"] = ("nl-NL", "Dutch"), ["pl"] = ("pl-PL", "Polish"),
        ["pt"] = ("pt-BR", "Portuguese"), ["ro"] = ("ro-RO", "Romanian"), ["ru"] = ("ru-RU", "Russian"), ["sk"] = ("sk-SK", "Slovak"), ["sr"] = ("sr-RS", "Serbian"),
        ["sv"] = ("sv-SE", "Swedish"), ["th"] = ("th-TH", "Thai"), ["tr"] = ("tr-TR", "Turkish"), ["uk"] = ("uk-UA", "Ukrainian"), ["vi"] = ("vi-VN", "Vietnamese"),
        ["zh"] = ("cmn-CN", "Chinese"),
    };

    public static IReadOnlyCollection<string> Codes => All.Keys;

    /// <summary>The language of a locale such as "fi-FI", or English when the controller doesn't speak it.</summary>
    public static string Of(string? locale)
    {
        var code = (locale ?? "").Split('-', '_')[0].Trim().ToLowerInvariant();
        code = code is "no" or "nn" ? "nb" : code;
        return All.ContainsKey(code) ? code : English;
    }

    public static string VoiceLocaleOf(string code) => All[code].Voice;

    /// <summary>Its name in English, for the AI.</summary>
    public static string NameOf(string code) => All[code].Name;
}
