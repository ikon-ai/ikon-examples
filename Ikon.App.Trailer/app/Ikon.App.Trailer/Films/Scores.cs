/// <summary>
/// The music of a trailer. The music service doesn't say whether it trains on what it is sent, so it gets only words written here: the writer
/// picks one of these by name, and nothing that the person or the writer wrote goes along.
/// </summary>
public static class Scores
{
    public const string Usual = "epic";

    /// <summary>A minute of music costs as much as four pictures, and no trailer needs more.</summary>
    public const double LongestSeconds = 60;

    private static readonly Dictionary<string, string> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["epic"] = "A full orchestra with low brass, a wordless choir and big drums, slow and heavy.",
        ["tense"] = "A ticking pulse, low strings that climb and a distant alarm, fast and tight.",
        ["comic"] = "Pizzicato strings, a tuba and a snare drum that play it far too seriously, at a marching tempo.",
        ["tender"] = "A felt piano and a small string section, slow and warm, that grow into a full orchestra.",
        ["eerie"] = "A detuned music box, bowed metal and a very low drone, slow and cold.",
        ["heroic"] = "French horns, soaring strings and a snare drum, bright and driving.",
    };

    public static IReadOnlyCollection<string> Names => Kinds.Keys;

    /// <returns>The kind that the writer named, or the usual one for anything else that it wrote there.</returns>
    public static string Of(string? written) => written != null && Kinds.ContainsKey(written.Trim()) ? written.Trim().ToLowerInvariant() : Usual;

    /// <summary>What the music service is sent.</summary>
    /// <param name="written">What the script says about the music.</param>
    /// <param name="titleAt">The second at which the title comes.</param>
    public static string PromptFor(string? written, double seconds, double titleAt) =>
        string.Create(CultureInfo.InvariantCulture, $"""
            Instrumental music for a cinema trailer of {seconds:0} seconds. {Kinds[Of(written)]}
            It starts almost empty, leaves room for a narrator, and builds in steps until second {titleAt - 0.6:0}. There everything
            stops for half a second. At second {titleAt:0} one huge hit lands and rings out to the end. No vocals.
            """);
}
