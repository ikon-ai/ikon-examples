/// <summary>How a song can sound.</summary>
/// <param name="Name">What the maker reads.</param>
/// <param name="Sound">What the music model gets. It names no artist and no song.</param>
public sealed record Style(string Id, string Name, string Sound);

/// <summary>The styles to choose from. Add your own here.</summary>
public static class Styles
{
    public static IReadOnlyList<Style> All { get; } =
    [
        new("soul", "Warm soul", "Upbeat soul-pop with electric piano, round bass, handclaps, brushed drums and a small horn section. 104 BPM, major key. One friendly lead singer, and friends join in the chorus."),
        new("ukulele", "Ukulele", "Sunny campfire folk with ukulele, upright bass, shaker, handclaps and glockenspiel. 112 BPM, major key. One friendly lead singer, and a group of friends in the chorus."),
        new("piano", "Tender piano", "A tender ballad with felt piano, soft strings and light brushed drums. 84 BPM, major key. One warm, close singer, and soft harmony voices in the chorus."),
        new("country", "Country", "Cheerful country two-step with acoustic guitar, pedal steel, fiddle, walking bass and train-beat drums. 116 BPM, major key. One easy-going singer, and harmony voices in the chorus."),
        new("disco", "Disco", "Joyful disco with four-on-the-floor drums, octave bass, rhythm guitar, strings and horns. 116 BPM. One bright lead singer, and a group in the chorus."),
        new("swing", "Big band", "Playful swing with walking bass, brushed drums, piano, clarinet and a small brass section. 124 BPM, major key. One charming singer, and the band answers in the chorus."),
    ];

    public static Style Find(string? id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];
}
