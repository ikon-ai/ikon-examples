/// <summary>Which voice speaks a line to a listener. The app has two voice services, and a person sounds alike in both.</summary>
/// <param name="IsSecond">Whether the second service speaks it.</param>
/// <param name="Name">The voice's name at that service.</param>
/// <param name="Locale">The language as that service takes it.</param>
public sealed record Spoken(bool IsSecond, string Name, string Locale);

public static class Cast
{
    // The first service has a voice for every language of the table but these, which the second speaks
    private static readonly string[] OnlySecond = ["ms", "fil"];

    // A voice of the first service, and the voice of the second that takes its place: both low or both high
    private static readonly (string First, string Second)[] Pairs =
    [
        ("Charon", "Andrew"), ("Fenrir", "Brian"), ("Orus", "Davis"), ("Puck", "Derek"), ("Iapetus", "Ryan"), ("Algieba", "Steffan"),
        ("Kore", "Ava"), ("Aoede", "Emma"), ("Leda", "Jenny"), ("Zephyr", "Cora"), ("Callirrhoe", "Nancy"), ("Despina", "Serena"),
        ("Gacrux", "Evelyn"), ("Enceladus", "Christopher"), ("Sulafat", "Amanda"),
    ];

    public static IReadOnlyList<string> Low { get; } = [.. Pairs[..6].Select(p => p.First)];

    public static IReadOnlyList<string> High { get; } = [.. Pairs[6..12].Select(p => p.First)];

    /// <param name="voice">The voice of a seat.</param>
    public static Spoken For(string voice, string language)
    {
        var code = Languages.Of(language).Code;

        if (OnlySecond.Contains(code))
        {
            return new Spoken(true, $"en-US-{Pairs.First(p => p.First == voice).Second}MultilingualNeural", code);
        }

        // The first service names its languages with a region, and guesses a wrong one for these
        return new Spoken(false, voice, code switch
        {
            "ta" => "ta-IN",
            "zh" => "cmn-CN",
            _ => code,
        });
    }
}
