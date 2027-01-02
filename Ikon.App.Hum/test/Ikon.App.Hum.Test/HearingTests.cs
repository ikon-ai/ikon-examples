/// <summary>
/// Plays made-up voices to the hearing code of the browser, as a hundred frames of pitch and loudness a second. The voices wobble, slide,
/// breathe and are out of tune. scripts/check-hearing.mjs does the same with real sound, which takes too long for a test.
/// </summary>
public class HearingTests
{
    private const string Hummed = "55@0+4 59@4+4 62@8+8 60@16+6 59@22+2 57@24+8 54@32+4 57@36+4 60@40+4 57@44+4 55@48+16";

    [Theory]
    [InlineData(0, 0, 0.03, 100)]
    [InlineData(0.42, 0.3, 0.08, 100)]
    [InlineData(-0.35, 0.45, 0.07, 84)]
    [InlineData(0.2, 0.25, 0.05, 132)]
    public void A_wobbling_sliding_voice_out_of_tune_is_heard_as_the_notes_it_meant(double off, double wobble, double slide, double tempo)
    {
        var meant = Tunes.Of(4, 7, false, 4, Hummed, tempo);

        var heard = Voice.Hum(meant, off, wobble, slide).Hear();

        Assert.Equal(meant.Notes.Select(n => (n.At, n.Pitch)), heard.Notes.Select(n => (n.At, n.Pitch)));
        Assert.InRange(heard.Tempo, tempo * 0.97, tempo * 1.03);
        Assert.Equal((7, false, 4, 4), (heard.Tonic, heard.IsMinor, heard.Meter, heard.Bars));
    }

    [Fact]
    public void Three_beats_and_a_minor_key_are_heard()
    {
        var meant = Tunes.Of(3, 9, true, 4, "57@0+8 60@8+4 59@12+8 57@20+4 56@24+4 59@28+4 62@32+4 60@36+4 57@40+8", 120);

        var heard = Voice.Hum(meant, 0.1, 0.2, 0.05).Hear();

        Assert.Equal((3, 9, true), (heard.Meter, heard.Tonic, heard.IsMinor));
    }

    [Fact]
    public void The_same_pitch_sung_again_is_two_notes_and_a_wobble_is_one()
    {
        var again = Voice.Hum(Tunes.Of(4, 0, false, 2, "60@0+4 60@4+4 60@8+4 60@12+4 62@16+8"), 0, 0.1, 0.03, gap: 0.02).Hear();
        var held = Voice.Hum(Tunes.Of(4, 0, false, 2, "60@0+16 62@16+8"), 0, 0.5, 0.03).Hear();

        Assert.Equal([60, 60, 60, 60, 62], again.Notes.Select(n => n.Pitch));
        Assert.Equal([60, 62], held.Notes.Select(n => n.Pitch));
    }

    [Fact]
    public void Breaths_and_a_noisy_room_make_no_notes()
    {
        var voice = Voice.Hum(Tunes.Of(4, 0, false, 2, "60@0+4 64@4+4 67@8+4 64@16+4 60@24+8"), 0, 0.2, 0.05);
        voice.Breathe(at: 0.05);
        voice.Breathe(at: 2.0);

        Assert.Equal(5, voice.Hear().Notes.Count);
    }

    [Fact]
    public void Knocks_on_a_table_are_a_rhythm_without_notes()
    {
        var heard = Voice.Knock([0, 0.6, 0.9, 1.2, 1.8, 2.4]).Hear();

        Assert.True(heard.IsTapped);
        Assert.Equal([0, 4, 6, 8, 12, 16], heard.Notes.Select(n => n.At));
    }

    [Fact]
    public void Silence_is_no_tune()
    {
        Assert.True(Voice.Knock([]).IsNothing());
    }

    [Theory]
    [InlineData(98)]
    [InlineData(261.6)]
    [InlineData(1318.5)]
    public void The_pitch_of_a_voice_or_a_whistle_is_right_to_a_twentieth_of_a_semitone(double hertz)
    {
        Assert.InRange(Voice.PitchOf(hertz) - (69 + 12 * Math.Log2(hertz / 440)), -0.05, 0.05);
    }
}
