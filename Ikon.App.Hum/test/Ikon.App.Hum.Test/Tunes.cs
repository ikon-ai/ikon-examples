/// <summary>Made-up tunes for the tests.</summary>
internal static class Tunes
{
    /// <summary>Four bars in G major that end at home.</summary>
    public static Tune Major { get; } = Of(4, 7, false, 4, "67@0+4 71@4+4 74@8+8 72@16+6 71@22+2 69@24+8 66@32+4 69@36+4 72@40+4 69@44+4 67@48+16");

    /// <summary>Four bars in D minor with two notes that lead into the first bar.</summary>
    public static Tune Minor { get; } = Of(4, 2, true, 4, "57@-4+2 60@-2+2 62@0+6 64@6+2 65@8+8 67@16+4 65@20+4 64@24+8 60@32+6 62@38+2 64@40+8 62@48+10");

    public static Tune Waltz { get; } = Of(3, 0, false, 4, "64@0+8 67@8+4 65@12+8 62@20+4 59@24+4 62@28+4 65@32+4 64@36+4 60@40+8");

    public static Tune Of(int meter, int tonic, bool isMinor, int bars, string notes, double tempo = 100) => new(tempo, meter, tonic, isMinor, bars, false, false,
        [.. Regex.Matches(notes, @"(\d+)@(-?\d+)\+(\d+)").Select(m => new Note(Number(m.Groups[2]), Number(m.Groups[3]), Number(m.Groups[1])))]);

    // A test run may have a culture that writes a minus sign in another way
    private static int Number(Group digits) => int.Parse(digits.Value, System.Globalization.CultureInfo.InvariantCulture);

    public static Song Song(Tune tune, string style) => Directing.Apply(global::Song.From(tune), new Direction(Style: style));
}
