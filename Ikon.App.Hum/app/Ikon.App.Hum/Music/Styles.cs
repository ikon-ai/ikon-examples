/// <summary>The drums of the kit, in the order of "kit" in public/sounds/sounds.json.</summary>
public enum Drum
{
    Kick, Snare, Ghost, Rim, Hat, Hat2, Open, Pedal, Ride, Crash, Tom, Floor, Shaker, Shaker2, Clap, Conga, Tumba, Tambourine, Stick, Thud, Brush,
}

public enum BassLine
{
    Walking, Bossa, Two, Octaves, Drop, Long, Funk, Waltz,
}

/// <summary>What the chord player does at one place of a bar.</summary>
/// <param name="Which">Which notes of the chord: -1 for all of them, else one, counted from the lowest.</param>
public sealed record Strum(int At, int Long, double Loud, int Which = -1);

/// <summary>One drum's row in a pattern: X loud, x usual, o soft, . nothing. Each letter is a sixteenth. Rows of two bars are fine.</summary>
public sealed record Row(Drum Drum, string Hits);

/// <summary>How the band plays. Everything that makes one style different from another is here.</summary>
/// <param name="Meter">Beats in a bar. A tune with another number is changed to fit.</param>
/// <param name="Slowest">Beats a minute.</param>
/// <param name="Swing">0 for even eighths, 1 for long and short ones.</param>
/// <param name="IsRich">Chords of four notes.</param>
/// <param name="IsEarly">Chords near the end of a bar already belong to the next one.</param>
/// <param name="Sounds">What the players play, one instrument for each.</param>
/// <param name="Strums">The bars the chord player goes through, one after another.</param>
/// <param name="Drums">Three levels, from calm to full. Each level is played on top of the one before it.</param>
/// <param name="Fill">What leads into the next round, in the second half of a bar.</param>
public sealed record Style(string Id, string Name, int Meter, double Slowest, double Fastest, double Swing, bool IsRich, bool IsEarly, string[] Sounds, BassLine Bass, Strum[][] Strums, Row[][] Drums, Row[] Fill);

/// <summary>The styles the band knows. A new one is one more entry here.</summary>
public static class Styles
{
    private static readonly Row[] TomFill = [new(Drum.Tom, "..x...x."), new(Drum.Floor, "....x..x"), new(Drum.Snare, "x..o....")];
    private static readonly Row[] SoftFill = [new(Drum.Rim, "..x..x.."), new(Drum.Tom, "......xx")];

    public static readonly IReadOnlyList<Style> All =
    [
        new("swing", "Swing", 4, 84, 184, 1, true, false, ["bass", "piano", "trumpet", "clarinet"], BassLine.Walking,
            [[new(0, 3, 0.75), new(6, 2, 0.6)], [new(6, 2, 0.7), new(12, 3, 0.5)], [new(0, 2, 0.6), new(6, 6, 0.75)], [new(2, 2, 0.5), new(8, 3, 0.7), new(14, 2, 0.55)]],
            [
                [new(Drum.Ride, "x...X.o.x...X.o."), new(Drum.Pedal, "....x.......x...")],
                [new(Drum.Kick, "o...o...o...o..."), new(Drum.Rim, "............x...")],
                [new(Drum.Ghost, "......o.......x."), new(Drum.Snare, "..........x.....")],
            ],
            [new(Drum.Snare, "x.o.x.x."), new(Drum.Floor, "......x."), new(Drum.Kick, "....x...")]),

        new("bossa", "Bossa nova", 4, 92, 156, 0, true, true, ["bass", "guitar", "sax", "flute"], BassLine.Bossa,
            [[new(0, 4, 0.75), new(4, 2, 0.5), new(6, 4, 0.7), new(12, 2, 0.6)], [new(2, 2, 0.55), new(6, 2, 0.65), new(10, 4, 0.7), new(14, 2, 0.6)]],
            [
                [new(Drum.Rim, "x.....x.....x.......x.....x....."), new(Drum.Hat, "o.o.o.o.o.o.o.o."), new(Drum.Kick, "o.....o.o.....o.")],
                [new(Drum.Shaker, "x...x...x...x..."), new(Drum.Shaker2, "..o...o...o...o."), new(Drum.Pedal, "....o.......o...")],
                [new(Drum.Conga, "......x.......x."), new(Drum.Tumba, "............x..."), new(Drum.Kick, "x.....x.x.....x.")],
            ],
            SoftFill),

        new("folk", "Folk", 4, 76, 150, 0.12, false, false, ["bass", "guitar", "clarinet", "flute"], BassLine.Two,
            [[new(0, 4, 0.7, 0), new(4, 3, 0.75), new(6, 2, 0.45), new(8, 4, 0.6, 1), new(12, 3, 0.75), new(14, 2, 0.45)]],
            [
                [new(Drum.Kick, "x.......x......."), new(Drum.Brush, "....x.......x..."), new(Drum.Shaker, "o.o.o.o.o.o.o.o.")],
                [new(Drum.Tambourine, "....x.......x..."), new(Drum.Kick, "..........o.....")],
                [new(Drum.Snare, "....x.......x..."), new(Drum.Hat, "x.x.x.x.x.x.x.x."), new(Drum.Clap, "....o.......o...")],
            ],
            [new(Drum.Snare, "x.x.x.xx"), new(Drum.Kick, "x...x...")]),

        new("ballad", "Ballad", 4, 50, 92, 0, true, false, ["bass", "piano", "sax", "clarinet"], BassLine.Long,
            [[new(0, 8, 0.6, 0), new(2, 6, 0.4, 1), new(4, 6, 0.5, 2), new(6, 4, 0.4, 3), new(8, 6, 0.5, 2), new(10, 4, 0.35, 1), new(12, 4, 0.45, 3), new(14, 2, 0.35, 2)]],
            [
                [new(Drum.Brush, "o...x...o...x..."), new(Drum.Pedal, "....o.......o...")],
                [new(Drum.Rim, "....x.......x..."), new(Drum.Kick, "x.........o.....")],
                [new(Drum.Ride, "x.o.x.o.x.o.x.o."), new(Drum.Ghost, "....x.......x..x")],
            ],
            SoftFill),

        new("disco", "Disco", 4, 104, 134, 0, true, false, ["deep", "epiano", "trumpet", "flute"], BassLine.Octaves,
            [[new(2, 1, 0.7), new(6, 1, 0.7), new(10, 1, 0.7), new(13, 1, 0.45), new(14, 2, 0.7)], [new(2, 1, 0.7), new(6, 1, 0.7), new(9, 1, 0.45), new(10, 2, 0.7), new(14, 1, 0.7)]],
            [
                [new(Drum.Thud, "X...X...X...X..."), new(Drum.Open, "..x...x...x...x."), new(Drum.Clap, "....x.......x...")],
                [new(Drum.Hat, "x.oxx.oxx.oxx.ox"), new(Drum.Snare, "....x.......x...")],
                [new(Drum.Tambourine, "o.x.o.x.o.x.o.x."), new(Drum.Conga, "...x..x....x..x.")],
            ],
            [new(Drum.Snare, "x.xxxxxx"), new(Drum.Tom, "..x.x..."), new(Drum.Open, "......x.")]),

        new("reggae", "Reggae", 4, 62, 104, 0.35, false, false, ["deep", "epiano", "trumpet", "clarinet"], BassLine.Drop,
            [[new(4, 1, 0.8), new(12, 1, 0.8)], [new(4, 1, 0.8), new(6, 1, 0.4), new(12, 1, 0.8), new(14, 1, 0.4)]],
            [
                [new(Drum.Kick, "........X......."), new(Drum.Rim, "........X......."), new(Drum.Hat, "o.x.o.x.o.x.o.x.")],
                [new(Drum.Shaker, "x...x...x...x..."), new(Drum.Rim, "...........o..o.")],
                [new(Drum.Kick, "x...x...x...x..."), new(Drum.Conga, "......x.......xx")],
            ],
            TomFill),

        new("funk", "Funk", 4, 80, 122, 0.1, true, true, ["deep", "epiano", "sax", "clarinet"], BassLine.Funk,
            [[new(3, 1, 0.65), new(6, 2, 0.75), new(11, 1, 0.55)], [new(2, 1, 0.6), new(7, 1, 0.7), new(10, 2, 0.75), new(15, 1, 0.5)]],
            [
                [new(Drum.Kick, "X..x......x....."), new(Drum.Snare, "....X.......X..."), new(Drum.Hat, "x.x.x.x.x.x.x.x.")],
                [new(Drum.Ghost, ".......o.o.....o"), new(Drum.Hat2, ".o.o.o.o.o.o.o.o")],
                [new(Drum.Open, "..............x."), new(Drum.Clap, "....x.......x..."), new(Drum.Tambourine, "..x...x...x...x.")],
            ],
            [new(Drum.Snare, "x.oxx.xx"), new(Drum.Tom, "..x..x.."), new(Drum.Kick, "x...x...")]),

        new("waltz", "Waltz", 3, 84, 192, 0.35, true, false, ["bass", "piano", "clarinet", "flute"], BassLine.Waltz,
            [[new(4, 3, 0.6), new(8, 3, 0.5)], [new(4, 3, 0.6), new(8, 2, 0.5), new(10, 2, 0.35)]],
            [
                [new(Drum.Kick, "x..........."), new(Drum.Pedal, "....x...x...")],
                [new(Drum.Brush, "o...x...x..."), new(Drum.Ride, "x.....o.x...")],
                [new(Drum.Snare, "....o...o..."), new(Drum.Tambourine, "....x...x...")],
            ],
            [new(Drum.Snare, "x.x."), new(Drum.Tom, "..xx")]),

        new("lullaby", "Lullaby", 3, 56, 112, 0, false, false, ["bass", "kalimba", "sax", "flute"], BassLine.Long,
            [[new(0, 6, 0.6, 0), new(2, 4, 0.4, 1), new(4, 4, 0.5, 2), new(6, 4, 0.4, 3), new(8, 4, 0.45, 2), new(10, 2, 0.35, 1)]],
            [
                [new(Drum.Shaker, "o...o...o...")],
                [new(Drum.Brush, "x......o....")],
                [new(Drum.Rim, "........o..."), new(Drum.Kick, "o...........")],
            ],
            [new(Drum.Shaker, "o.o.")]),
    ];

    public static Style Find(string? id) => All.FirstOrDefault(s => s.Id == id) ?? All[0];

    /// <summary>The style a tune asks for by itself.</summary>
    public static Style For(Tune tune)
    {
        var busy = tune.Notes.Count / (double)(tune.Bars * tune.Meter);
        return Find(tune switch
        {
            { Meter: 3, Tempo: < 100 } => "lullaby",
            { Meter: 3 } => "waltz",
            { Tempo: < 78 } => "ballad",
            { IsTapped: true } => "funk",
            { IsSwung: true } => "swing",
            { IsMinor: true, Tempo: < 98 } => "reggae",
            { IsMinor: true } => "bossa",
            { Tempo: > 108 and < 134 } when busy > 1.1 => "disco",
            { Tempo: > 116 } => "swing",
            _ => "folk",
        });
    }
}
