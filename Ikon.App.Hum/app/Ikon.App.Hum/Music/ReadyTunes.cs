/// <summary>Tunes that the band plays before anybody has hummed one. They were written for this app.</summary>
public static class ReadyTunes
{
    public static readonly IReadOnlyList<Song> All =
    [
        Of("Paper Boats", "bossa", 116, 4, tonic: 0, isMinor: false,
            "67@0+6 64@6+2 67@8+4 69@12+4 72@16+10 71@26+2 69@28+4 69@32+6 65@38+2 69@40+4 72@44+4 67@48+12 " +
            "64@64+6 67@70+2 72@72+4 74@76+4 76@80+6 74@86+2 72@88+4 69@92+4 74@96+6 72@102+2 71@104+4 67@108+4 72@112+12"),

        Of("Nine Lanterns", "waltz", 138, 3, tonic: 9, isMinor: true,
            "69@0+8 72@8+4 71@12+8 64@20+4 69@24+4 71@28+4 72@32+4 76@36+12 74@48+8 77@56+4 76@60+8 72@68+4 71@72+4 69@76+4 68@80+4 69@84+10"),

        Of("Tin Bicycle", "swing", 132, 4, tonic: 5, isMinor: false,
            "65@0+2 69@2+2 72@4+4 74@8+2 72@10+6 69@16+4 70@20+2 69@22+2 67@24+6 67@32+2 70@34+2 74@36+4 76@40+2 74@42+6 70@48+4 69@52+2 67@54+2 72@56+8 " +
            "65@64+2 69@66+2 72@68+4 77@72+4 74@76+4 72@80+4 69@84+4 74@88+2 72@90+6 70@96+2 69@98+2 67@100+4 72@104+2 64@106+2 67@108+4 65@112+12"),

        Of("Small Hours", "ballad", 68, 4, tonic: 7, isMinor: true,
            "74@0+6 72@6+2 70@8+8 69@16+4 70@20+4 67@24+8 75@32+6 74@38+2 72@40+4 70@44+4 69@48+12 " +
            "74@64+6 72@70+2 70@72+4 74@76+4 79@80+8 77@88+4 74@92+4 72@96+4 70@100+4 69@104+4 66@108+4 67@112+14"),
    ];

    /// <param name="notes">For each note pitch@place+length, in sixteenths.</param>
    private static Song Of(string name, string style, double tempo, int meter, int tonic, bool isMinor, string notes)
    {
        var read = notes.Split(' ').Select(n => n.Split('@', '+').Select(int.Parse).ToArray()).Select(n => new Note(n[1], n[2], n[0], n[1] % 8 == 0 ? 0.9 : 0.78)).ToList();
        var tune = new Tune(tempo, meter, tonic, isMinor, 8, style == "swing", false, read);
        return new Song(name, tune, Plan.For(tune) with { Style = style }, []);
    }
}
