/// <summary>Which voice speaks a line to its listener.</summary>
/// <param name="IsSecond">Whether the second voice service speaks it.</param>
/// <param name="Name">The voice's name at that service.</param>
/// <param name="Locale">The language as that service takes it.</param>
public sealed record Spoken(bool IsSecond, string Name, string Locale);

/// <summary>Each half has one stock voice, so the two are told apart by ear. Nobody's own voice is copied.</summary>
public static class Cast
{
    // The first service has a voice for every language of the app but these, which the second speaks
    private static readonly string[] OnlySecond = ["ms", "fil"];

    /// <param name="speaker">The half that said the line.</param>
    /// <param name="language">The language the line is spoken in.</param>
    public static Spoken For(Side speaker, string language)
    {
        var code = Languages.Of(language).Code;
        var (first, second) = speaker == Side.Near ? ("Charon", "Andrew") : ("Aoede", "Emma");

        if (OnlySecond.Contains(code))
        {
            return new Spoken(true, $"en-US-{second}MultilingualNeural", code);
        }

        // The first service names its languages with a region, and guesses a wrong one for these
        return new Spoken(false, first, code switch
        {
            "ta" => "ta-IN",
            "zh" => "cmn-CN",
            _ => code,
        });
    }
}
